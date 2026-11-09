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

    private const uint WM_MOVING = 0x0216;
    private const int SW_SHOWNOACTIVATE = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out RECT rect);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    private const uint LWA_ALPHA = 0x2;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);

    private readonly nint _hwnd = CreateWindowEx(0, "STATIC", "test", 0, 0, 0, 10, 10, 0, 0, 0, 0);
    private readonly WindowsWidgetWindowPlatform _platform = new();
    private readonly List<nint> _extra = [];

    public void Dispose()
    {
        foreach (var h in _extra)
            DestroyWindow(h);
        DestroyWindow(_hwnd);
        _platform.Dispose();
    }

    /// <summary>자석 시험용 위젯 창을 만든다 (화면 가운데쯤, 숨김 상태).</summary>
    private nint MakeWidget(int x, int y, int w, int h, bool show, double inset = 0)
    {
        var hwnd = CreateWindowEx(0, "STATIC", "other", 0, x, y, w, h, 0, 0, 0, 0);
        _extra.Add(hwnd);
        _platform.Apply(hwnd, new WidgetWindowOptions(false, inset));
        if (show)
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        return hwnd;
    }

    private static int Px(nint hwnd, double dip)
    {
        var dpi = GetDpiForWindow(hwnd);
        return (int)Math.Round(dip * (dpi > 0 ? dpi / 96.0 : 1));
    }

    /// <summary>WM_MOVING을 보내고 (결과, 고쳐진 사각형)을 돌려준다.</summary>
    private (nint? Result, RECT Rect) Move(nint hwnd, RECT proposed)
    {
        var p = Marshal.AllocHGlobal(Marshal.SizeOf<RECT>());
        try
        {
            Marshal.StructureToPtr(proposed, p, false);
            var result = _platform.ProcessMessage(hwnd, WM_MOVING, 0, p);
            return (result, Marshal.PtrToStructure<RECT>(p));
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    private static RECT Box(int left, int top, int size = 100) => new() { Left = left, Top = top, Right = left + size, Bottom = top + size };

    [Fact]
    public void Moving_near_another_widget_snaps_beside_it()
    {
        var other = MakeWidget(600, 400, 200, 200, show: true);
        _platform.Apply(_hwnd, Plain);
        GetWindowRect(other, out var o);
        var gap = Px(_hwnd, 6);

        var (result, rect) = Move(_hwnd, Box(o.Right + gap + 3, o.Top));

        Assert.Equal((nint)1, result);
        Assert.Equal(o.Right + gap, rect.Left);
        Assert.Equal(o.Right + gap + 100, rect.Right);
        Assert.Equal(o.Top, rect.Top);
    }

    [Fact]
    public void Moving_far_from_everything_is_left_alone()
    {
        MakeWidget(600, 400, 200, 200, show: true);
        _platform.Apply(_hwnd, Plain);
        // 화면 가장자리와도 멀어야 시험이 모니터 크기에 흔들리지 않는다
        var (result, rect) = Move(_hwnd, Box(660, 700));

        Assert.Null(result);
        Assert.Equal(Box(660, 700).Left, rect.Left);
        Assert.Equal(Box(660, 700).Top, rect.Top);
    }

    [Fact]
    public void Snap_measures_from_the_card_inset()
    {
        var other = MakeWidget(600, 400, 200, 200, show: true, inset: 8);
        _platform.Apply(_hwnd, Plain);
        GetWindowRect(other, out var o);
        var cardRight = o.Right - Px(other, 8);
        var gap = Px(_hwnd, 6);

        var (result, rect) = Move(_hwnd, Box(cardRight + gap + 3, o.Top + Px(other, 8)));

        Assert.Equal((nint)1, result);
        Assert.Equal(cardRight + gap, rect.Left);
    }

    [Fact]
    public void Hidden_widgets_are_ignored_by_the_magnet()
    {
        var other = MakeWidget(600, 400, 200, 200, show: false);
        _platform.Apply(_hwnd, Plain);
        GetWindowRect(other, out var o);
        var gap = Px(_hwnd, 6);

        var (result, _) = Move(_hwnd, Box(o.Right + gap + 3, o.Top));

        Assert.Null(result);
    }

    [Fact]
    public void Forgotten_windows_are_ignored_by_the_magnet()
    {
        var other = MakeWidget(600, 400, 200, 200, show: true);
        _platform.Apply(_hwnd, Plain);
        GetWindowRect(other, out var o);
        var gap = Px(_hwnd, 6);
        _platform.Forget(other);

        var (result, _) = Move(_hwnd, Box(o.Right + gap + 3, o.Top));

        Assert.Null(result);
    }

    [Fact]
    public void Repeated_TaskbarCreated_raises_once()
    {
        long now = 1000;
        using var platform = new WindowsWidgetWindowPlatform(() => now);
        var raised = 0;
        platform.DesktopRestarted += (_, _) => raised++;
        var message = RegisterWindowMessage("TaskbarCreated");

        platform.ProcessMessage(_hwnd, message, 0, 0);
        platform.ProcessMessage(_hwnd, message, 0, 0);
        Assert.Equal(1, raised);

        now += 2001;
        platform.ProcessMessage(_hwnd, message, 0, 0);
        Assert.Equal(2, raised);
    }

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
    public void New_layered_window_gets_opaque_attributes()
    {
        // 레이어드 속성이 없는 레이어드 창은 그려지지 않는다 (Avalonia 위젯 창이 보이지 않던 문제)
        _platform.Apply(_hwnd, Plain);

        Assert.True(GetLayeredWindowAttributes(_hwnd, out _, out var alpha, out var flags));
        Assert.Equal(255, alpha);
        Assert.NotEqual(0u, flags & LWA_ALPHA);
    }

    [Fact]
    public void Click_through_before_apply_also_gets_opaque_attributes()
    {
        _platform.SetClickThrough(_hwnd, true);

        Assert.NotEqual(0, Ex() & WS_EX_LAYERED);
        Assert.True(GetLayeredWindowAttributes(_hwnd, out _, out var alpha, out var flags));
        Assert.Equal(255, alpha);
        Assert.NotEqual(0u, flags & LWA_ALPHA);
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
