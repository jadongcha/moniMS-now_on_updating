using System.Runtime.InteropServices;

namespace MoniMS.Platform.Windows.Tray;

/// <summary>트레이 아이콘(<see cref="WindowsTrayIcon"/>)만 쓰는 Win32 선언.</summary>
internal static unsafe partial class TrayNative
{
    // ---------- 창 ----------
    internal const uint WS_POPUP = 0x80000000;
    internal const uint WM_NULL = 0x0000;
    internal const uint WM_CONTEXTMENU = 0x007B;
    internal const uint WM_LBUTTONDBLCLK = 0x0203;
    internal const uint WM_APP = 0x8000;
    internal const int ERROR_CLASS_ALREADY_EXISTS = 1410;

    [StructLayout(LayoutKind.Sequential)]
    internal struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public nint lpszMenuName;
        public nint lpszClassName;
        public nint hIconSm;
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    internal static partial ushort RegisterClassEx(in WNDCLASSEXW windowClass);

    [LibraryImport("user32.dll", EntryPoint = "UnregisterClassW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool UnregisterClass(string className, nint instance);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindow(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    internal static partial nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial nint GetModuleHandle(string? moduleName);

    // ---------- 메뉴 ----------
    internal const uint MIIM_STATE = 0x0001;
    internal const uint MIIM_ID = 0x0002;
    internal const uint MIIM_SUBMENU = 0x0004;
    internal const uint MIIM_STRING = 0x0040;
    internal const uint MIIM_FTYPE = 0x0100;
    internal const uint MFT_STRING = 0x0000;
    internal const uint MFT_SEPARATOR = 0x0800;
    internal const uint MFS_DISABLED = 0x0003;
    internal const uint MFS_CHECKED = 0x0008;
    internal const uint MFS_DEFAULT = 0x1000;
    internal const uint TPM_RIGHTBUTTON = 0x0002;
    internal const uint TPM_RETURNCMD = 0x0100;

    [StructLayout(LayoutKind.Sequential)]
    internal struct MENUITEMINFOW
    {
        public uint cbSize;
        public uint fMask;
        public uint fType;
        public uint fState;
        public uint wID;
        public nint hSubMenu;
        public nint hbmpChecked;
        public nint hbmpUnchecked;
        public nint dwItemData;
        public nint dwTypeData;
        public uint cch;
        public nint hbmpItem;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll", EntryPoint = "InsertMenuItemW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool InsertMenuItem(nint menu, uint item, [MarshalAs(UnmanagedType.Bool)] bool byPosition,
        in MENUITEMINFOW info);

    /// <summary>TPM_RETURNCMD면 고른 항목의 ID, 취소하면 0.</summary>
    [LibraryImport("user32.dll")]
    internal static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);

    // ---------- 아이콘 ----------
    internal const int SM_CXSMICON = 49;
    internal const uint LR_DEFAULTCOLOR = 0x0000;
    internal const uint IconResourceVersion = 0x00030000;
    internal static readonly nint IDI_APPLICATION = 32512;

    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial int LookupIconIdFromDirectoryEx(byte* directory, [MarshalAs(UnmanagedType.Bool)] bool icon,
        int width, int height, uint flags);

    [LibraryImport("user32.dll", SetLastError = true)]
    internal static partial nint CreateIconFromResourceEx(byte* bits, uint size, [MarshalAs(UnmanagedType.Bool)] bool icon,
        uint version, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    internal static partial nint LoadIcon(nint instance, nint name);

    [LibraryImport("user32.dll")]
    internal static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll")]
    internal static partial uint GetDpiForSystem();

    // ---------- 알림 영역 ----------
    internal const uint NIM_ADD = 0x0;
    internal const uint NIM_MODIFY = 0x1;
    internal const uint NIM_DELETE = 0x2;
    internal const uint NIM_SETVERSION = 0x4;
    internal const uint NIF_MESSAGE = 0x01;
    internal const uint NIF_ICON = 0x02;
    internal const uint NIF_TIP = 0x04;
    internal const uint NIF_INFO = 0x10;
    internal const uint NIF_SHOWTIP = 0x80;
    internal const uint NIIF_INFO = 0x1;
    internal const uint NIIF_WARNING = 0x2;
    internal const uint NOTIFYICON_VERSION_4 = 4;

    /// <summary>NOTIFYICONDATAW. uTimeout과 uVersion은 같은 자리(공용체)라 uVersion 하나로 둔다.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
        public uint dwState;
        public uint dwStateMask;
        public fixed char szInfo[256];
        public uint uVersion;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    /// <summary>구조체 크기 확인용 (테스트).</summary>
    internal static int NotifyIconDataSize => sizeof(NOTIFYICONDATAW);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool Shell_NotifyIcon(uint message, in NOTIFYICONDATAW data);
}
