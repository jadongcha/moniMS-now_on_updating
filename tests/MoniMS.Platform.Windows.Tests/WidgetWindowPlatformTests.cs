using System.Runtime.InteropServices;
using MoniMS.Core.Desktop;
using MoniMS.Platform.Windows.Desktop;

namespace MoniMS.Platform.Windows.Tests;

public sealed partial class WidgetWindowPlatformTests : IDisposable
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const long WS_EX_APPWINDOW = 0x40000;
    private const long WS_EX_LAYERED = 0x80000;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const uint WM_WINDOWPOSCHANGING = 0x0046;
    private const uint WM_STYLECHANGING = 0x007C;
    private const uint SWP_NOZORDER = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public nint hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct STYLESTRUCT
    {
        public uint styleOld, styleNew;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    private readonly nint _hwnd = CreateWindowEx(0, "STATIC", "test", 0, 0, 0, 10, 10, 0, 0, 0, 0);
    private readonly WindowsWidgetWindowPlatform _platform = new();

    public void Dispose() => DestroyWindow(_hwnd);

    private long Ex() => GetWindowLongPtr(_hwnd, GWL_EXSTYLE);

    private static readonly WidgetWindowOptions Plain = new(false);

    [Fact]
    public void Apply_sets_tool_window_layered_and_noactivate()
    {
        Assert.NotEqual(0, _hwnd);
        _platform.Apply(_hwnd, Plain);

        var ex = Ex();
        Assert.Equal(WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE, ex & (WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE));
        Assert.Equal(0, ex & WS_EX_APPWINDOW);
    }

    [Fact]
    public void Activatable_window_has_no_noactivate()
    {
        _platform.Apply(_hwnd, new WidgetWindowOptions(true));

        var ex = Ex();
        Assert.Equal(0, ex & WS_EX_NOACTIVATE);
        Assert.NotEqual(0, ex & WS_EX_TOOLWINDOW);
    }

    [Fact]
    public void SetClickThrough_toggles_transparent_and_keeps_layered()
    {
        _platform.Apply(_hwnd, Plain);

        _platform.SetClickThrough(_hwnd, true);
        Assert.NotEqual(0, Ex() & WS_EX_TRANSPARENT);
        Assert.NotEqual(0, Ex() & WS_EX_LAYERED);

        _platform.SetClickThrough(_hwnd, false);
        Assert.Equal(0, Ex() & WS_EX_TRANSPARENT);
        Assert.NotEqual(0, Ex() & WS_EX_LAYERED);
    }

    [Fact]
    public void Apply_again_restores_lost_styles()
    {
        _platform.Apply(_hwnd, Plain);
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, 0); // 숨겼다 보이면 OS가 지우는 상황

        _platform.Apply(_hwnd, Plain);

        var ex = Ex();
        Assert.NotEqual(0, ex & WS_EX_TOOLWINDOW);
        Assert.NotEqual(0, ex & WS_EX_LAYERED);
        Assert.NotEqual(0, ex & WS_EX_NOACTIVATE);
    }

    [Fact]
    public void Apply_again_keeps_the_click_through_state()
    {
        _platform.Apply(_hwnd, Plain);
        _platform.SetClickThrough(_hwnd, true);
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, 0);

        _platform.Apply(_hwnd, Plain);

        Assert.NotEqual(0, Ex() & WS_EX_TRANSPARENT);
    }

    [Fact]
    public void Style_change_message_keeps_the_wanted_style()
    {
        _platform.Apply(_hwnd, Plain);
        _platform.SetClickThrough(_hwnd, true);
        var p = Marshal.AllocHGlobal(Marshal.SizeOf<STYLESTRUCT>());
        try
        {
            // 누군가 필요한 스타일을 빼고 새 스타일을 쓰려는 상황
            Marshal.StructureToPtr(new STYLESTRUCT { styleOld = 0, styleNew = (uint)WS_EX_APPWINDOW }, p, false);

            var result = _platform.ProcessMessage(_hwnd, WM_STYLECHANGING, GWL_EXSTYLE, p);

            Assert.Null(result);
            long s = Marshal.PtrToStructure<STYLESTRUCT>(p).styleNew;
            Assert.NotEqual(0, s & WS_EX_TRANSPARENT);
            Assert.NotEqual(0, s & WS_EX_TOOLWINDOW);
            Assert.NotEqual(0, s & WS_EX_LAYERED);
            Assert.NotEqual(0, s & WS_EX_NOACTIVATE);
            Assert.Equal(0, s & WS_EX_APPWINDOW);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    [Fact]
    public void Position_change_message_forces_bottom()
    {
        var p = Marshal.AllocHGlobal(Marshal.SizeOf<WINDOWPOS>());
        try
        {
            Marshal.StructureToPtr(new WINDOWPOS { hwnd = _hwnd, hwndInsertAfter = 0, flags = 0 }, p, false);

            var result = _platform.ProcessMessage(_hwnd, WM_WINDOWPOSCHANGING, 0, p);

            Assert.Null(result);
            Assert.Equal(1, Marshal.PtrToStructure<WINDOWPOS>(p).hwndInsertAfter);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    [Fact]
    public void Position_change_without_zorder_is_left_alone()
    {
        var p = Marshal.AllocHGlobal(Marshal.SizeOf<WINDOWPOS>());
        try
        {
            Marshal.StructureToPtr(new WINDOWPOS { hwnd = _hwnd, hwndInsertAfter = 0, flags = SWP_NOZORDER }, p, false);

            _platform.ProcessMessage(_hwnd, WM_WINDOWPOSCHANGING, 0, p);

            Assert.Equal(0, Marshal.PtrToStructure<WINDOWPOS>(p).hwndInsertAfter);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    [Fact]
    public void TaskbarCreated_raises_DesktopRestarted()
    {
        var raised = 0;
        _platform.DesktopRestarted += (_, _) => raised++;

        var result = _platform.ProcessMessage(_hwnd, RegisterWindowMessage("TaskbarCreated"), 0, 0);

        Assert.Equal(1, raised);
        Assert.Null(result);
    }

    [Fact]
    public void Other_messages_return_null()
    {
        Assert.Null(_platform.ProcessMessage(_hwnd, 0x0001, 0, 0));
    }

    [Fact]
    public void Forget_clears_the_state()
    {
        _platform.Apply(_hwnd, Plain);
        _platform.SetClickThrough(_hwnd, true);

        _platform.Forget(_hwnd);
        _platform.Apply(_hwnd, Plain);

        Assert.Equal(0, Ex() & WS_EX_TRANSPARENT);
    }
}
