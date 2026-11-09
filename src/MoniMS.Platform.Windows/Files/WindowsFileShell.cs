using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Platform.Windows.Files;

/// <summary>
/// 파일 위젯의 Windows 셸 동작: 열기, 연결 프로그램, 속성, 복사·이동·삭제, 클립보드, 이름 바꾸기, 우클릭 메뉴.
/// 복사·이동·삭제는 파일 탐색기와 같은 Windows 대화상자(진행률, 이름 충돌, 휴지통 확인)를 쓴다.
/// 오래 걸릴 수 있는 것은 별도 STA 스레드에서 실행해서 위젯(과 같은 UI 스레드의 다른 위젯)이 멈추지 않게 한다.
/// </summary>
public sealed partial class WindowsFileShell : IFileShell, IDisposable
{
    /// <summary>클립보드 소유 창. 처음 쓸 때 호출한 스레드(UI)에서 만든다.</summary>
    private nint _clipboardOwner;

    private nint ClipboardOwner => EnsureClipboardOwner();

    /// <summary>소유 창을 (없으면) 만들어 핸들을 돌려준다. 클립보드는 열지 않는다.</summary>
    internal nint EnsureClipboardOwner() => _clipboardOwner != 0 ? _clipboardOwner
        : _clipboardOwner = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, 0, 0);

    public void Dispose()
    {
        if (_clipboardOwner == 0)
            return;
        DestroyWindow(_clipboardOwner);
        _clipboardOwner = 0;
    }

    public FileViewSettings GetViewSettings()
    {
        var state = new byte[64]; // SHELLSTATE (첫 DWORD가 비트 필드)
        SHGetSetSettings(state, SSF_SHOWALLOBJECTS | SSF_SHOWSUPERHIDDEN | SSF_NOCONFIRMRECYCLE, false);
        var bits = BitConverter.ToUInt32(state, 0);
        return new FileViewSettings((bits & (1u << 0)) != 0, (bits & (1u << 15)) != 0, (bits & (1u << 2)) == 0);
    }

    /// <summary>기본 프로그램으로 연다. 연결된 프로그램이 없으면 Windows가 "연결 프로그램" 창을 띄운다.</summary>
    public Task OpenAsync(string path, nint owner) => RunSta("Open", () =>
    {
        using var _ = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            ErrorDialog = true,
            ErrorDialogParentHandle = owner,
        });
    });

    /// <summary>"연결 프로그램 선택" 창.</summary>
    public Task OpenWithAsync(string path, nint owner) => RunSta("OpenWith", () =>
    {
        var info = new OPENASINFO { pcszFile = path, oaifInFlags = OAIF_ALLOW_REGISTRATION | OAIF_REGISTER_EXT | OAIF_EXEC };
        var hr = SHOpenWithDialog(owner, ref info);
        if (hr < 0)
            Marshal.ThrowExceptionForHR(hr); // 취소(HRESULT_CANCELLED)는 RunSta가 OperationCanceledException으로 바꾼다
    });

    /// <summary>파일 탐색기에서 그 폴더를 연다.</summary>
    public Task OpenFolderAsync(string folder) => RunSta("OpenFolder", () =>
    {
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    });

    /// <summary>파일 탐색기에서 항목이 있는 폴더를 열고 그 항목을 선택한다.</summary>
    public Task RevealAsync(string path) => RunSta("Reveal", () =>
    {
        var pidl = ILCreateFromPathW(path);
        if (pidl == 0)
            throw new FileNotFoundException("Item not found.", path);
        try
        {
            Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(pidl, 0, 0, 0));
        }
        finally
        {
            ILFree(pidl);
        }
    });

    /// <summary>
    /// 복사 또는 이동. 진행률·이름 충돌 창은 Windows가 띄운다. 끝나면 성공 여부(사용자가 중단하면 false).
    /// 같은 폴더에 복사하면 Windows가 "- 복사본" 이름을 붙인다.
    /// </summary>
    public Task<bool> TransferAsync(IReadOnlyList<string> sources, string targetFolder, TransferAction action, nint owner)
    {
        if (action == TransferAction.None || sources.Count == 0)
            return Task.FromResult(false);
        ushort flags = FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR;
        if (action == TransferAction.Copy && FileTransferRules.AllIn(sources, targetFolder))
            flags |= FOF_RENAMEONCOLLISION;
        return RunFileOperation(action == TransferAction.Move ? FO_MOVE : FO_COPY, sources, targetFolder, flags, owner);
    }

    /// <summary>휴지통으로 (permanently면 영구 삭제, Windows가 항상 확인한다).</summary>
    public Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently, nint owner)
    {
        var flags = permanently ? (ushort)0 : FOF_ALLOWUNDO;
        // 휴지통으로 보낼 때는 파일 탐색기의 "삭제 확인 대화 상자 표시" 설정을 따른다
        if (!permanently && !GetViewSettings().ConfirmRecycle)
            flags |= FOF_NOCONFIRMATION | FOF_WANTNUKEWARNING;
        return RunFileOperation(FO_DELETE, paths, null, flags, owner);
    }

    private static Task<bool> RunFileOperation(uint func, IReadOnlyList<string> sources, string? target, ushort flags, nint owner) =>
        RunSta("FileOperation", () =>
        {
            var from = Marshal.StringToHGlobalUni(string.Join('\0', sources) + "\0\0");
            var to = target is null ? 0 : Marshal.StringToHGlobalUni(target + "\0\0");
            try
            {
                var op = new SHFILEOPSTRUCTW { hwnd = owner, wFunc = func, pFrom = from, pTo = to, fFlags = flags };
                var result = SHFileOperationW(ref op);
                // 0이 아니어도 Windows가 이미 오류를 보여 준 경우가 대부분이라 결과만 알린다
                return result == 0 && !op.fAnyOperationsAborted;
            }
            finally
            {
                Marshal.FreeHGlobal(from);
                if (to != 0)
                    Marshal.FreeHGlobal(to);
            }
        });

    /// <summary>이름 바꾸기 (같은 폴더 안). 대소문자만 바꾸는 것도 된다. 호출한 스레드에서 바로 실행한다.</summary>
    /// <exception cref="IOException">이미 같은 이름이 있거나 사용 중 등</exception>
    public string Rename(string path, string newName)
    {
        var target = Path.Combine(Path.GetDirectoryName(path)!, newName);
        if (!MoveFileExW(path, target, 0))
        {
            var error = Marshal.GetLastPInvokeError();
            var localizer = Localizer.Instance;
            throw new IOException(error switch
            {
                ERROR_ALREADY_EXISTS or ERROR_FILE_EXISTS => localizer.Format("File.Error.Exists", newName),
                ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION => localizer["File.Error.InUse"],
                ERROR_ACCESS_DENIED => localizer["File.Error.RenameDenied"],
                ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND => localizer["File.Error.Gone"],
                _ => new Win32Exception(error).Message,
            });
        }
        return target;
    }

    /// <summary>복사·잘라내기: 파일 탐색기에 붙여 넣어도 된다.</summary>
    public void SetClipboard(IReadOnlyList<string> paths, bool cut) => FileClipboard.SetFiles(ClipboardOwner, paths, cut);

    /// <summary>클립보드의 파일 (없으면 빈 목록) 과 잘라내기였는지.</summary>
    public (IReadOnlyList<string> Paths, bool Cut) GetClipboard() => FileClipboard.GetFiles(ClipboardOwner);

    public bool ClipboardHasFiles() => FileClipboard.HasFiles();

    /// <summary>잘라낸 파일을 붙여 넣은 뒤 (파일 탐색기처럼 클립보드를 비운다). 그사이 다른 것을 복사했으면 그대로 둔다.</summary>
    public void ClearClipboardIfStill(IReadOnlyList<string> paths)
    {
        try
        {
            var (current, cut) = FileClipboard.GetFiles(ClipboardOwner);
            if (cut && current.SequenceEqual(paths, StringComparer.OrdinalIgnoreCase))
                FileClipboard.Clear(ClipboardOwner);
        }
        catch (IOException)
        {
            // 다른 프로그램이 클립보드를 잠그고 있다: 비우지 못해도 붙여 넣기는 끝났다
        }
    }

    /// <summary>"경로로 복사": 따옴표로 감싼 전체 경로, 여러 개면 줄마다.</summary>
    public void CopyPaths(IEnumerable<string> paths) =>
        FileClipboard.SetText(ClipboardOwner, string.Join(Environment.NewLine, paths.Select(p => $"\"{p}\"")));

    // 메뉴는 창의 메시지 루프를 빌려 쓰므로 UI 스레드에서 동기로 실행한다 (WPF와 같다)
    public void ShowItemsMenu(nint owner, IReadOnlyList<string> paths, int x, int y, bool extended, Func<string, bool>? handleVerb) =>
        ShellContextMenu.ShowForItems(owner, paths, x, y, extended, handleVerb);

    public void ShowFolderMenu(nint owner, string folder, int x, int y, bool extended) =>
        ShellContextMenu.ShowForFolder(owner, folder, x, y, extended);

    public void ShowProperties(nint owner, IReadOnlyList<string> paths)
    {
        if (paths.Count > 0)
            ShellContextMenu.InvokeVerb(owner, paths, "properties");
    }

    /// <summary>셸 호출은 STA가 필요하고 오래 걸릴 수 있다 (네트워크 드라이브, 진행률 창 등).</summary>
    private static Task<object?> RunSta(string name, Action action) => RunSta<object?>(name, () =>
    {
        action();
        return null;
    });

    private static Task<T> RunSta<T>(string name, Func<T> func)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                result.TrySetResult(func());
            }
            catch (Exception ex) when (IsCancelled(ex))
            {
                result.TrySetCanceled();
            }
            catch (Exception ex)
            {
                result.TrySetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "MoniMS.Shell." + name,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    /// <summary>사용자가 Windows 대화상자(관리자 권한 확인, 연결 프로그램 선택)를 취소한 경우.</summary>
    private static bool IsCancelled(Exception ex) => ex switch
    {
        Win32Exception w => w.NativeErrorCode == ERROR_CANCELLED,
        COMException c => c.HResult == HRESULT_CANCELLED,
        _ => false,
    };

    // ---------- Win32 ----------

    private const uint SSF_SHOWALLOBJECTS = 0x00000001;
    private const uint SSF_NOCONFIRMRECYCLE = 0x00008000;
    private const uint SSF_SHOWSUPERHIDDEN = 0x00040000;

    private const uint FO_MOVE = 1;
    private const uint FO_COPY = 2;
    private const uint FO_DELETE = 3;
    private const ushort FOF_RENAMEONCOLLISION = 0x0008;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOCONFIRMMKDIR = 0x0200;
    private const ushort FOF_WANTNUKEWARNING = 0x4000;

    private const int OAIF_ALLOW_REGISTRATION = 0x1;
    private const int OAIF_REGISTER_EXT = 0x2;
    private const int OAIF_EXEC = 0x4;
    private const nint HWND_MESSAGE = -3;
    private const int ERROR_CANCELLED = 1223;
    private const int HRESULT_CANCELLED = unchecked((int)0x800704C7);

    private const int ERROR_FILE_NOT_FOUND = 2;
    private const int ERROR_PATH_NOT_FOUND = 3;
    private const int ERROR_ACCESS_DENIED = 5;
    private const int ERROR_SHARING_VIOLATION = 32;
    private const int ERROR_LOCK_VIOLATION = 33;
    private const int ERROR_FILE_EXISTS = 80;
    private const int ERROR_ALREADY_EXISTS = 183;

    [StructLayout(LayoutKind.Sequential)]
    private struct SHFILEOPSTRUCTW
    {
        public nint hwnd;
        public uint wFunc;
        public nint pFrom;
        public nint pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public nint hNameMappings;
        public nint lpszProgressTitle;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENASINFO
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string pcszFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pcszClass;
        public int oaifInFlags;
    }

    // 구조체에 문자열이 있어 소스 생성 P/Invoke 대신 DllImport (WPF 쪽과 같다)
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCTW lpFileOp);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHOpenWithDialog(nint hwndParent, ref OPENASINFO poainfo);

    [LibraryImport("shell32.dll")]
    private static partial void SHGetSetSettings([In, Out] byte[] lpss, uint dwMask, [MarshalAs(UnmanagedType.Bool)] bool bSet);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ILCreateFromPathW(string pszPath);

    [LibraryImport("shell32.dll")]
    private static partial void ILFree(nint pidl);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(nint pidlFolder, uint cidl, nint apidl, uint dwFlags);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileExW(string existing, string newName, uint flags);
}
