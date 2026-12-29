using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Platform.Windows.Files;

namespace MoniMS.Platform.Windows.Desktop;

/// <summary>
/// 위젯 창을 "바탕화면에 붙은" 상태로 만든다 (핸들만 받으므로 WPF·Avalonia 어디서나 쓴다).
/// - 소유자(owner)를 Progman(바탕화면)으로 설정 → Win+D(바탕화면 보기)에도 사라지지 않음
/// - 항상 Z순서 맨 아래(HWND_BOTTOM) 유지 → 다른 창을 가리지 않음
/// - 작업표시줄/Alt+Tab에 표시 안 함, 포커스를 빼앗지 않음 (키보드가 필요한 창은 Activatable)
/// </summary>
public sealed partial class WindowsWidgetWindowPlatform : IWidgetWindowPlatform, IDisposable
{
    private const int GWL_EXSTYLE = -20;
    private const int GWLP_HWNDPARENT = -8;
    private const long WS_EX_TRANSPARENT = 0x00000020;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_APPWINDOW = 0x00040000;
    private const long WS_EX_LAYERED = 0x00080000;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const uint LWA_ALPHA = 0x2;
    private const uint WM_MOVING = 0x0216;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint WM_WINDOWPOSCHANGING = 0x0046;
    private const uint WM_STYLECHANGING = 0x007C;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private static readonly nint HWND_BOTTOM = 1;

    /// <summary>explorer.exe가 재시작되면 브로드캐스트되는 메시지.</summary>
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential)]
    private struct STYLESTRUCT
    {
        public uint styleOld;
        public uint styleNew;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public nint hwnd;
        public nint hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    /// <summary>창별로 원하는 상태. 숨겼다 보이거나 프레임워크가 스타일을 다시 써도 이 값으로 강제한다.</summary>
    private sealed record WindowState(bool Activatable, bool ClickThrough, double SnapInset = 0);

    /// <summary>위젯 사이 간격 (DIP).</summary>
    private const double SnapGap = 6;

    /// <summary>화면 가장자리와의 간격 (DIP).</summary>
    private const double SnapEdgeMargin = 24;

    /// <summary>이만큼 가까워지면 붙는다 (DIP).</summary>
    private const double SnapThreshold = 8;

    /// <summary>explorer 재시작 알림 사이의 최소 간격 (ms). 브로드캐스트가 위젯 창마다 오기 때문에 한 번만 낸다.</summary>
    private const long RestartDedupeMs = 2000;

    private readonly Func<long> _tickCount;
    private readonly object _restartLock = new();
    private long? _lastRestartTick;

    public WindowsWidgetWindowPlatform() : this(() => Environment.TickCount64)
    {
    }

    /// <summary>시계를 바꿔 끼울 수 있는 시험용 생성자.</summary>
    internal WindowsWidgetWindowPlatform(Func<long> tickCount)
    {
        _tickCount = tickCount;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    public void Dispose() => SystemEvents.SessionSwitch -= OnSessionSwitch;

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
            SessionLockChanged?.Invoke(this, true);
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
            SessionLockChanged?.Invoke(this, false);
    }

    private readonly ConcurrentDictionary<nint, WindowState> _states = new();

    public event EventHandler? DesktopRestarted;

    public event EventHandler<bool>? SessionLockChanged;

    public void Apply(nint handle, WidgetWindowOptions options)
    {
        if (handle == 0)
            return;
        // 클릭 통과 상태는 Show 사이에도 기억해 둔 값을 그대로 쓴다
        _states.AddOrUpdate(handle,
            _ => new WindowState(options.Activatable, false, options.SnapInset),
            (_, old) => old with { Activatable = options.Activatable, SnapInset = options.SnapInset });

        var ex = (long)GetWindowLongPtr(handle, GWL_EXSTYLE);
        SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)EnforceExStyle(handle, (uint)ex));
        EnsureLayeredAttributes(handle);

        var progman = DesktopWindowFinder.Progman;
        if (progman != 0)
            SetWindowLongPtr(handle, GWLP_HWNDPARENT, progman);

        SetWindowPos(handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>
    /// 클릭 통과: WS_EX_LAYERED + WS_EX_TRANSPARENT 조합이면 마우스 입력이 아래 창(바탕화면 아이콘)으로 간다.
    /// </summary>
    public void SetClickThrough(nint handle, bool enabled)
    {
        if (handle == 0)
            return;
        _states.AddOrUpdate(handle,
            _ => new WindowState(false, enabled),
            (_, old) => old with { ClickThrough = enabled });

        var ex = (long)GetWindowLongPtr(handle, GWL_EXSTYLE);
        SetWindowLongPtr(handle, GWL_EXSTYLE, (nint)EnforceExStyle(handle, (uint)ex));
        EnsureLayeredAttributes(handle);
        SetWindowPos(handle, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    /// <summary>
    /// 막 레이어드가 된 창에 불투명(알파 255) 레이어드 속성을 준다.
    /// 레이어드 창은 SetLayeredWindowAttributes나 UpdateLayeredWindow 중 하나가 불려야 화면에 그려진다.
    /// WPF는 투명 창을 UpdateLayeredWindow로 그렸지만 Avalonia는 이 창을 그렇게 그리지 않으므로,
    /// 아무도 속성을 정하지 않은 창(GetLayeredWindowAttributes가 실패)은 보이지 않는다.
    /// 이 플랫폼을 쓰는 창은 UpdateLayeredWindow를 쓰지 않으므로 속성을 정해도 그리기 방식과 부딪히지 않는다.
    /// 이미 속성이 있으면(누군가 정해 둔 알파) 건드리지 않는다.
    /// </summary>
    private static void EnsureLayeredAttributes(nint handle)
    {
        if (!GetLayeredWindowAttributes(handle, out _, out _, out _))
            SetLayeredWindowAttributes(handle, 0, 255, LWA_ALPHA);
    }

    /// <remarks>
    /// 셸 우클릭 메뉴가 처리한 메시지와 WM_MOVING은 그 결과를 돌려준다. 그 밖에는 구조체를 제자리에서 고칠 뿐이라
    /// null(기본 처리 계속)을 돌려준다. WPF 쪽 훅과 같다.
    /// </remarks>
    public nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam)
    {
        // 셸 우클릭 메뉴가 열려 있으면 그 메뉴의 그리기 메시지를 먼저 넘긴다
        if (ShellContextMenu.HandleMessage((int)message, wParam, lParam, out var menuResult))
            return menuResult;
        if (message == WM_WINDOWPOSCHANGING && lParam != 0)
        {
            // 누가 위로 올리려고 해도 항상 맨 아래로
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((pos.flags & SWP_NOZORDER) == 0)
            {
                pos.hwndInsertAfter = HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        else if (message == WM_STYLECHANGING && wParam == GWL_EXSTYLE && lParam != 0)
        {
            // 프레임워크가 확장 스타일을 덮어써 WS_EX_TRANSPARENT 등이 빠지는 경우를 막는다
            var ss = Marshal.PtrToStructure<STYLESTRUCT>(lParam);
            var desired = EnforceExStyle(handle, ss.styleNew);
            if (desired != ss.styleNew)
            {
                ss.styleNew = desired;
                Marshal.StructureToPtr(ss, lParam, false);
            }
        }
        else if (message == WM_MOVING && lParam != 0)
        {
            return SnapMovingRect(handle, lParam);
        }
        else if (message == TaskbarCreatedMessage)
        {
            // 브로드캐스트는 위젯 창마다 오므로 직전에 낸 뒤 2초 안에 온 것은 무시한다
            lock (_restartLock)
            {
                var now = _tickCount();
                if (_lastRestartTick is { } last && now - last <= RestartDedupeMs)
                    return null;
                _lastRestartTick = now;
            }
            DesktopRestarted?.Invoke(this, EventArgs.Empty);
        }
        return null;
    }

    /// <summary>
    /// 위젯 자석 (<see cref="WidgetSnap"/>): 끌기 중 WM_MOVING에서 갈 자리를 다른 위젯·화면 가장자리에 가지런히 고친다.
    /// 보이는 카드(창에서 SnapInset만큼 안쪽)끼리 맞춘다.
    /// </summary>
    /// <returns>사각형을 고쳤으면 1 (WM_MOVING의 "처리함"), 아니면 null.</returns>
    private nint? SnapMovingRect(nint handle, nint lParam)
    {
        if (!_states.TryGetValue(handle, out var state))
            return null;
        var proposed = Marshal.PtrToStructure<RECT>(lParam);
        var scale = Scale(handle);
        var moving = ToSnap(proposed).Deflate(Px(state.SnapInset, scale));

        var others = new List<SnapRect>();
        foreach (var (other, otherState) in _states)
        {
            if (other != handle && IsWindowVisible(other) && GetWindowRect(other, out var r))
                others.Add(ToSnap(r).Deflate(Px(otherState.SnapInset, Scale(other))));
        }

        var monitor = MonitorFromRect(ref proposed, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
            return null;

        var (dx, dy) = WidgetSnap.Offset(moving, others, ToSnap(info.rcWork),
            Px(SnapGap, scale), Px(SnapEdgeMargin, scale), Px(SnapThreshold, scale));
        if (dx == 0 && dy == 0)
            return null;
        var snapped = new RECT { Left = proposed.Left + dx, Top = proposed.Top + dy, Right = proposed.Right + dx, Bottom = proposed.Bottom + dy };
        Marshal.StructureToPtr(snapped, lParam, false);
        return 1;
    }

    private static double Scale(nint hwnd)
    {
        var dpi = GetDpiForWindow(hwnd);
        return dpi > 0 ? dpi / 96.0 : 1;
    }

    private static int Px(double dip, double scale) => (int)Math.Round(dip * scale);

    private static SnapRect ToSnap(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    /// <summary>
    /// 바탕화면 위젯이 다른 창에 완전히 가려졌는지 (예: 최대화된 창, 전체 화면 게임).
    /// 가려졌다고 잘못 판단하면 보이는 GIF가 멈추므로, 확실히 불투명한 일반 창 하나가 위젯을 통째로 덮을 때만 true.
    /// </summary>
    public bool IsOccluded(nint handle)
    {
        if (!GetWindowRect(handle, out var target))
            return false;
        var myPid = (uint)Environment.ProcessId;
        var covered = false;
        // EnumWindows는 위(앞)에서 아래 순서. 위젯보다 아래 창은 볼 필요가 없다.
        EnumWindows((h, _) =>
        {
            if (h == handle)
                return false;
            if (!IsWindowVisible(h) || IsIconic(h))
                return true;
            GetWindowThreadProcessId(h, out var pid);
            if (pid == myPid)
                return true; // 설정 창, 정보 위젯
            // 클릭 통과 오버레이, 반투명할 수 있는 창, 도구 창은 가린다고 보지 않는다
            var ex = (long)GetWindowLongPtr(h, GWL_EXSTYLE);
            if ((ex & (WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW)) != 0)
                return true;
            // 다른 가상 데스크톱 창 / 숨겨진 UWP 창
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;
            if (GetWindowRect(h, out var r) && r.Left <= target.Left && r.Top <= target.Top && r.Right >= target.Right && r.Bottom >= target.Bottom)
            {
                covered = true;
                return false;
            }
            return true;
        }, 0);
        return covered;
    }

    public void Forget(nint handle) => _states.TryRemove(handle, out _);

    /// <summary>창에 있어야 할 확장 스타일을 기억된 상태대로 만든다.</summary>
    private uint EnforceExStyle(nint handle, uint style)
    {
        long s = style;
        s = (s | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED) & ~WS_EX_APPWINDOW;
        if (!_states.TryGetValue(handle, out var state))
            return (uint)s;
        if (state.Activatable)
            s &= ~WS_EX_NOACTIVATE;
        s = state.ClickThrough ? s | WS_EX_TRANSPARENT : s & ~WS_EX_TRANSPARENT;
        return (uint)s;
    }

    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    // 콜백(delegate)은 소스 생성 P/Invoke가 지원하지 않아서 DllImport
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hWnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hWnd, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hWnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLayeredWindowAttributes(nint hWnd, out uint key, out byte alpha, out uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint hWnd, uint key, byte alpha, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hWnd, out RECT rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromRect(ref RECT rect, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MONITORINFO info);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
}
