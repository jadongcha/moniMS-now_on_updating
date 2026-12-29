using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Core.Tray;
using static MoniMS.Platform.Windows.Tray.TrayNative;

namespace MoniMS.Platform.Windows.Tray;

/// <summary>
/// Win32 알림 영역 아이콘 (Shell_NotifyIcon, NOTIFYICON_VERSION_4).
/// 숨긴 최상위 창 하나로 트레이 메시지를 받는다. 메시지 전용 창(HWND_MESSAGE)은 탐색기 재시작 때 오는
/// TaskbarCreated 방송을 받지 못하므로 쓰지 않는다. 따로 메시지 루프는 없다: 만든 스레드(UI 스레드)의
/// 메시지 루프(Avalonia)가 창 프로시저를 부른다. 그래서 만들기·Dispose는 같은 스레드에서 한다.
/// Win32 호출이 실패하면 경고 로그만 남기고 예외를 던지지 않는다.
/// </summary>
public sealed unsafe class WindowsTrayIcon : ITrayIcon
{
    private const string ClassName = "MoniMS.TrayWindow";
    private const uint IconId = 1;
    private const uint CallbackMessage = WM_APP + 1;
    private const int TipMax = 127;
    private const int InfoTitleMax = 63;
    private const int InfoMax = 255;

    /// <summary>explorer.exe가 (다시) 시작되면 방송되는 메시지.</summary>
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

    /// <summary>창 핸들 → 아이콘. 창 프로시저가 정적 함수라 여기서 인스턴스를 찾는다.</summary>
    private static readonly ConcurrentDictionary<nint, WindowsTrayIcon> Instances = new();

    // 창 클래스는 프로세스 전체에 하나. 마지막 인스턴스가 정리될 때 등록을 푼다.
    private static readonly Lock ClassLock = new();
    private static int _classUsers;

    private readonly ILogger _logger;
    private readonly string _tooltip;
    private readonly nint _icon;
    private readonly bool _ownsIcon;
    private bool _shown;
    private bool _disposed;

    public WindowsTrayIcon(byte[] icoBytes, string tooltip, ILogger<WindowsTrayIcon>? logger = null)
    {
        _logger = logger ?? NullLogger<WindowsTrayIcon>.Instance;
        _tooltip = Truncate(tooltip, TipMax);

        var size = GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem());
        _icon = CreateIcon(icoBytes, size > 0 ? size : 16);
        _ownsIcon = _icon != 0;
        if (_icon == 0)
        {
            _logger.LogWarning("Could not read the tray icon image; using the default application icon");
            _icon = LoadIcon(0, IDI_APPLICATION); // 시스템 공유 아이콘이라 지우지 않는다
        }

        WindowHandle = CreateMessageWindow();
    }

    /// <summary>
    /// 메시지를 받는 숨긴 창. 만들지 못했으면 0 (아이콘이 보이지 않을 뿐 앱은 계속 돈다).
    /// </summary>
    internal nint WindowHandle { get; }

    public Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }

    public event EventHandler? DoubleClicked;

    public void Show()
    {
        if (_disposed || _shown)
            return;
        // 실패해도 보인 상태로 둔다: 탐색기가 아직 준비되지 않았으면 TaskbarCreated 때 다시 넣는다
        _shown = true;
        AddIcon();
    }

    public void Notify(string title, string message, bool warning)
    {
        if (_disposed)
            return;
        if (!_shown)
        {
            _logger.LogInformation("Tray notification skipped because the icon is not shown: {Title}", title);
            return;
        }

        var data = NewNotifyData(title, message, warning);
        if (!Shell_NotifyIcon(NIM_MODIFY, in data))
            _logger.LogWarning("Showing the tray notification failed: {Title}", title);
    }

    /// <summary>알림 풍선용 NIM_MODIFY 데이터 (테스트용 internal).</summary>
    internal NOTIFYICONDATAW NewNotifyData(string title, string message, bool warning)
    {
        // NOTIFYICON_VERSION_4에서는 NIF_SHOWTIP을 빼고 고치면 기본 툴팁이 꺼진다
        var data = NewData(NIF_INFO | NIF_SHOWTIP);
        Copy(data.szInfoTitle, InfoTitleMax + 1, Truncate(title, InfoTitleMax));
        Copy(data.szInfo, InfoMax + 1, Truncate(message, InfoMax));
        data.dwInfoFlags = warning ? NIIF_WARNING : NIIF_INFO;
        return data;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_shown)
        {
            var data = NewData(0);
            if (!Shell_NotifyIcon(NIM_DELETE, in data))
                _logger.LogWarning("Removing the tray icon failed");
        }
        if (_ownsIcon)
            DestroyIcon(_icon);
        if (WindowHandle != 0)
        {
            Instances.TryRemove(WindowHandle, out _);
            if (!DestroyWindow(WindowHandle))
                _logger.LogWarning("Destroying the tray window failed (error {Error})", Marshal.GetLastPInvokeError());
            ReleaseWindowClass();
        }
    }

    // ---------- 순수 함수 (테스트용 internal) ----------

    /// <summary>Win32 메뉴는 '&amp;' 다음 글자를 밑줄 단축키로 먹으므로 두 번 써서 그대로 보이게 한다.</summary>
    internal static string EscapeMenuText(string text) => text.Replace("&", "&&", StringComparison.Ordinal);

    /// <summary>max 글자까지 자른다. 마지막이 서로게이트 쌍의 앞 반쪽이면 그것도 뺀다.</summary>
    internal static string Truncate(string text, int max)
    {
        if (text.Length <= max)
            return text;
        var cut = text[..max];
        return char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
    }

    /// <summary>
    /// .ico 파일에서 size×size에 가장 맞는 그림으로 아이콘을 만든다. 읽지 못하면 0.
    /// LookupIconIdFromDirectoryEx는 파일 형식(항목 16바이트, 그림 위치)이 아니라 리소스 형식
    /// (GRPICONDIR: 항목 14바이트, 그림 ID)을 읽으므로, 머리를 리소스 형식으로 바꿔 ID = 항목 번호 + 1로 넘긴다.
    /// </summary>
    internal static nint CreateIcon(byte[] ico, int size)
    {
        const int headerSize = 6, fileEntrySize = 16, groupEntrySize = 14;
        if (ico.Length < headerSize
            || BinaryPrimitives.ReadUInt16LittleEndian(ico) != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)) != 1)
            return 0;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        if (count == 0 || ico.Length < headerSize + count * fileEntrySize)
            return 0;

        var group = new byte[headerSize + count * groupEntrySize];
        ico.AsSpan(0, headerSize).CopyTo(group);
        for (var i = 0; i < count; i++)
        {
            // 너비·높이·색 수·예약·면·비트 수·크기(12바이트)는 같고, 마지막 위치(4바이트) 대신 ID(2바이트)
            var target = group.AsSpan(headerSize + i * groupEntrySize);
            ico.AsSpan(headerSize + i * fileEntrySize, 12).CopyTo(target);
            BinaryPrimitives.WriteUInt16LittleEndian(target[12..], (ushort)(i + 1));
        }

        int id;
        fixed (byte* directory = group)
            id = LookupIconIdFromDirectoryEx(directory, true, size, size, LR_DEFAULTCOLOR);
        if (id < 1 || id > count)
            return 0;

        var entry = ico.AsSpan(headerSize + (id - 1) * fileEntrySize);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
        if (length == 0 || offset >= (uint)ico.Length || length > (uint)ico.Length - offset)
            return 0;

        fixed (byte* bits = &ico[offset])
            return CreateIconFromResourceEx(bits, length, true, IconResourceVersion, size, size, LR_DEFAULTCOLOR);
    }

    /// <summary>
    /// 항목들로 팝업 메뉴를 만든다. 동작이 있고 사용 가능한 항목만 ID(하위 메뉴까지 1부터)를 받아 표에 들어간다.
    /// 만들지 못했으면 menu는 0. 메뉴는 부른 쪽이 DestroyMenu로 지운다 (하위 메뉴도 같이 지워진다).
    /// </summary>
    internal IReadOnlyDictionary<int, Action> BuildMenu(IReadOnlyList<TrayMenuItem> items, out nint menu)
    {
        var actions = new Dictionary<int, Action>();
        var nextId = 1;
        menu = FillMenu(items, actions, ref nextId);
        return actions;
    }

    private nint FillMenu(IReadOnlyList<TrayMenuItem> items, Dictionary<int, Action> actions, ref int nextId)
    {
        var menu = CreatePopupMenu();
        if (menu == 0)
        {
            _logger.LogWarning("Creating the tray menu failed (error {Error})", Marshal.GetLastPInvokeError());
            return 0;
        }

        uint position = 0;
        foreach (var item in items)
        {
            var info = new MENUITEMINFOW { cbSize = (uint)sizeof(MENUITEMINFOW) };
            if (item.IsSeparator)
            {
                info.fMask = MIIM_FTYPE;
                info.fType = MFT_SEPARATOR;
                if (Insert(menu, position, info, item))
                    position++;
                continue;
            }

            info.fMask = MIIM_FTYPE | MIIM_STATE | MIIM_ID | MIIM_STRING;
            info.fType = MFT_STRING;
            if (item.IsChecked)
                info.fState |= MFS_CHECKED;
            if (!item.IsEnabled)
                info.fState |= MFS_DISABLED;
            if (item.IsBold)
                info.fState |= MFS_DEFAULT;

            nint submenu = 0;
            var id = 0;
            if (item.Children is not null)
            {
                submenu = FillMenu(item.Children, actions, ref nextId);
                if (submenu != 0)
                {
                    info.fMask |= MIIM_SUBMENU; // MF_POPUP
                    info.hSubMenu = submenu;
                }
            }
            else if (item.IsEnabled && item.Click is not null)
            {
                id = nextId++;
                info.wID = (uint)id;
                actions[id] = item.Click;
            }

            bool inserted;
            fixed (char* text = EscapeMenuText(item.Text))
            {
                info.dwTypeData = (nint)text;
                inserted = Insert(menu, position, info, item);
            }
            if (inserted)
            {
                position++;
            }
            else
            {
                actions.Remove(id);
                if (submenu != 0)
                    DestroyMenu(submenu);
            }
        }
        return menu;
    }

    private bool Insert(nint menu, uint position, in MENUITEMINFOW info, TrayMenuItem item)
    {
        if (InsertMenuItem(menu, position, true, in info))
            return true;
        _logger.LogWarning("Adding the tray menu item '{Text}' failed (error {Error})", item.Text, Marshal.GetLastPInvokeError());
        return false;
    }

    // ---------- 창과 메시지 ----------

    private nint CreateMessageWindow()
    {
        var instance = GetModuleHandle(null);
        lock (ClassLock)
        {
            if (_classUsers == 0 && !RegisterWindowClass(instance))
                return 0;
            _classUsers++;
        }

        // 보이지 않는 WS_POPUP 최상위 창 (ShowWindow를 부르지 않는다)
        var hwnd = CreateWindowEx(0, ClassName, "MoniMS", WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
        if (hwnd == 0)
        {
            _logger.LogWarning("Creating the tray window failed (error {Error})", Marshal.GetLastPInvokeError());
            ReleaseWindowClass();
            return 0;
        }
        Instances[hwnd] = this;
        return hwnd;
    }

    private bool RegisterWindowClass(nint instance)
    {
        fixed (char* name = ClassName)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                // 정적 함수 포인터라 GC가 옮기거나 거둘 대리자가 없다
                lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WindowProc,
                hInstance = instance,
                lpszClassName = (nint)name,
            };
            if (RegisterClassEx(in windowClass) != 0)
                return true;
        }
        var error = Marshal.GetLastPInvokeError();
        if (error == ERROR_CLASS_ALREADY_EXISTS)
            return true; // 같은 창 프로시저로 이미 등록되어 있다
        _logger.LogWarning("Registering the tray window class failed (error {Error})", error);
        return false;
    }

    private void ReleaseWindowClass()
    {
        lock (ClassLock)
        {
            if (--_classUsers > 0)
                return;
            if (!UnregisterClass(ClassName, GetModuleHandle(null)))
                _logger.LogDebug("Unregistering the tray window class failed (error {Error})", Marshal.GetLastPInvokeError());
        }
    }

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        // 창을 만드는 중(WM_CREATE 등)에는 아직 표에 없다 → 기본 처리
        if (Instances.TryGetValue(hwnd, out var tray) && tray.HandleMessage(msg, wParam, lParam))
            return 0;
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>처리했으면 true. 예외는 여기서 모두 잡는다 (네이티브 경계를 넘으면 프로세스가 죽는다).</summary>
    private bool HandleMessage(uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (msg == CallbackMessage)
            {
                // NOTIFYICON_VERSION_4: LOWORD(lParam) = 이벤트, wParam = 화면 좌표 x·y (부호 있는 16비트)
                var notification = (uint)(lParam & 0xFFFF);
                if (notification == WM_LBUTTONDBLCLK)
                    DoubleClicked?.Invoke(this, EventArgs.Empty);
                else if (notification == WM_CONTEXTMENU)
                    ShowMenu(unchecked((short)(long)wParam), unchecked((short)((long)wParam >> 16)));
                return true;
            }
            if (TaskbarCreatedMessage != 0 && msg == TaskbarCreatedMessage)
            {
                if (_shown && !_disposed)
                {
                    _logger.LogInformation("Taskbar was recreated; adding the tray icon again");
                    // DPI 변경 때도 같은 방송이 와서 아이콘이 남아 있을 수 있다 → 지우고 다시 넣는다
                    var data = NewData(0);
                    Shell_NotifyIcon(NIM_DELETE, in data);
                    AddIcon();
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Handling a tray message failed");
            return true;
        }
        return false;
    }

    private void ShowMenu(int x, int y)
    {
        var provider = MenuProvider;
        if (provider is null || _disposed)
            return;

        var actions = BuildMenu(provider(), out var menu);
        if (menu == 0)
            return;
        int chosen;
        try
        {
            // 숨긴 창을 앞으로 가져와야 메뉴 바깥을 눌렀을 때 메뉴가 닫힌다
            SetForegroundWindow(WindowHandle);
            chosen = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, x, y, WindowHandle, 0);
            PostMessage(WindowHandle, WM_NULL, 0, 0);
        }
        finally
        {
            DestroyMenu(menu);
        }

        if (chosen != 0 && actions.TryGetValue(chosen, out var action))
            action();
    }

    private void AddIcon()
    {
        var data = NewData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        Copy(data.szTip, TipMax + 1, _tooltip);
        if (!Shell_NotifyIcon(NIM_ADD, in data))
            _logger.LogWarning("Adding the tray icon failed; it will be added again when the taskbar is recreated");
        // NIM_ADD가 실패를 알려도 실제로는 아이콘이 들어갔을 수 있다 (탐색기가 늦게 답한 경우).
        // 버전을 정하지 않으면 오른쪽 클릭 메뉴가 동작하지 않으므로 늘 시도한다. 아이콘이 없으면 실패할 뿐이다.
        data.uVersion = NOTIFYICON_VERSION_4;
        if (!Shell_NotifyIcon(NIM_SETVERSION, in data))
            _logger.LogWarning("Setting the tray icon version failed");
    }

    private NOTIFYICONDATAW NewData(uint flags) => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = WindowHandle,
        uID = IconId,
        uFlags = flags,
    };

    /// <summary>NUL로 끝나는 고정 버퍼(capacity 글자)에 복사한다. 넘치는 글자는 버린다 (보통 미리 Truncate로 자른다).</summary>
    private static void Copy(char* buffer, int capacity, string text)
    {
        var length = Math.Min(text.Length, capacity - 1);
        text.AsSpan(0, length).CopyTo(new Span<char>(buffer, capacity));
        buffer[length] = '\0';
    }
}
