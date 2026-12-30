using MoniMS.Core.Desktop;
using MoniMS.Platform.Linux.Desktop;

namespace MoniMS.Platform.Linux.Tests;

public sealed class X11WidgetWindowPlatformTests : IDisposable
{
    private readonly FakeX11Display _x = new();
    private string? _session = "x11";

    private X11WidgetWindowPlatform Create() => new(() => _x, () => _session);

    public void Dispose() => _x.Dispose();

    [Fact]
    public void Apply_appends_the_states_and_asks_the_window_manager()
    {
        // 창 관리자가 아직 창을 관리하기 전이면 속성을 읽고, 이미 관리 중이면 메시지를 따른다: 둘 다 한다
        Create().Apply(42, new WidgetWindowOptions(false));

        Assert.Equal(
        [
            "append 42 _NET_WM_STATE _NET_WM_STATE_BELOW,_NET_WM_STATE_STICKY,_NET_WM_STATE_SKIP_TASKBAR,_NET_WM_STATE_SKIP_PAGER",
            "state 42 add _NET_WM_STATE_BELOW,_NET_WM_STATE_STICKY",
            "state 42 add _NET_WM_STATE_SKIP_TASKBAR,_NET_WM_STATE_SKIP_PAGER",
            "flush",
        ], _x.Calls);
    }

    [Fact]
    public void Click_through_empties_the_input_shape_and_restores_it()
    {
        var platform = Create();

        platform.SetClickThrough(42, true);
        Assert.Equal(["shape-empty 42", "flush"], _x.Calls);

        _x.Calls.Clear();
        platform.SetClickThrough(42, false);
        Assert.Equal(["shape-reset 42", "flush"], _x.Calls);
    }

    [Fact]
    public void Apply_reapplies_remembered_click_through_until_forgotten()
    {
        var platform = Create();
        platform.SetClickThrough(42, true);

        _x.Calls.Clear();
        platform.Apply(42, new WidgetWindowOptions(false));
        Assert.Equal("shape-empty 42", _x.Calls[^2]);

        platform.Forget(42);
        _x.Calls.Clear();
        platform.Apply(42, new WidgetWindowOptions(false));
        Assert.DoesNotContain("shape-empty 42", _x.Calls);
    }

    [Fact]
    public void Handle_zero_is_ignored()
    {
        var platform = Create();

        platform.Apply(0, new WidgetWindowOptions(false));
        platform.SetClickThrough(0, true);

        Assert.False(platform.IsOccluded(0));
        Assert.Empty(_x.Calls);
    }

    [Fact]
    public void Without_a_display_everything_is_a_no_op()
    {
        var opens = 0;
        var platform = new X11WidgetWindowPlatform(() => { opens++; return null; }, () => "x11");

        for (var i = 0; i < 2; i++)
        {
            platform.Apply(42, new WidgetWindowOptions(false));
            platform.SetClickThrough(42, true);
            Assert.False(platform.IsOccluded(42));
            platform.Forget(42);
        }

        Assert.Equal(1, opens);
    }

    [Theory]
    [InlineData(0, 0, 100, 100, 10, 10, 50, 50, true)]
    [InlineData(10, 10, 50, 50, 10, 10, 50, 50, true)] // 딱 맞음
    [InlineData(11, 10, 50, 50, 10, 10, 50, 50, false)] // 1픽셀 모자람
    [InlineData(0, 0, 100, 40, 10, 10, 50, 50, false)]
    public void Covers_needs_the_whole_rectangle(int ox, int oy, int ow, int oh, int ix, int iy, int iw, int ih, bool expected) =>
        Assert.Equal(expected, X11WidgetWindowPlatform.Covers(new X11Rect(ox, oy, ow, oh), new X11Rect(ix, iy, iw, ih)));

    private void Stack(params nint[] windows) => _x.RootLists["_NET_CLIENT_LIST_STACKING"] = [.. windows];

    [Fact]
    public void Window_above_that_covers_the_widget_occludes_it()
    {
        _x.Frames[42] = new X11Rect(100, 100, 200, 200);
        _x.Frames[7] = new X11Rect(0, 0, 1920, 1080);
        Stack(42, 7);

        Assert.True(Create().IsOccluded(42));
    }

    [Fact]
    public void Window_below_the_widget_does_not_occlude()
    {
        _x.Frames[42] = new X11Rect(100, 100, 200, 200);
        _x.Frames[7] = new X11Rect(0, 0, 1920, 1080);
        Stack(7, 42);

        Assert.False(Create().IsOccluded(42));
    }

    [Fact]
    public void Hidden_or_unmapped_windows_do_not_occlude()
    {
        // 최소화된 창은 _NET_WM_STATE_HIDDEN, 다른 데스크톱의 창은 맵되어 있지 않다(사각형 없음)
        _x.Frames[42] = new X11Rect(100, 100, 200, 200);
        _x.Frames[7] = new X11Rect(0, 0, 1920, 1080);
        _x.WindowAtoms[(7, "_NET_WM_STATE")] = ["_NET_WM_STATE_HIDDEN"];
        Stack(42, 7, 8);

        Assert.False(Create().IsOccluded(42));
    }

    [Fact]
    public void Widget_missing_from_the_stack_is_not_occluded()
    {
        _x.Frames[42] = new X11Rect(100, 100, 200, 200);
        _x.Frames[7] = new X11Rect(0, 0, 1920, 1080);
        Stack(7);

        Assert.False(Create().IsOccluded(42));
    }

    [Fact]
    public void Wayland_session_never_reads_the_stack()
    {
        // Wayland 세션에서는 XWayland 창만 보여서 가린 창을 알 수 없다
        _session = "wayland";
        _x.Frames[42] = new X11Rect(100, 100, 200, 200);
        _x.Frames[7] = new X11Rect(0, 0, 1920, 1080);
        Stack(42, 7);

        Assert.False(Create().IsOccluded(42));
        Assert.DoesNotContain(_x.Calls, c => c.StartsWith("list ", StringComparison.Ordinal));
    }

    [Fact]
    public void ProcessMessage_is_not_used() => Assert.Null(Create().ProcessMessage(42, 0, 0, 0));
}
