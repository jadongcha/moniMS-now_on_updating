using MoniMS.Core.Presets;

namespace MoniMS.Core.Tests;

public class WidgetPlacementTests
{
    // A = 주 화면 2880×1800 @2.0 (0,0), B = 1920×1080 @1.0 (2880,0). 작업 영역은 아래 96 px 제외
    private static readonly ScreenArea A =
        new(new SnapRect(0, 0, 2880, 1800), new SnapRect(0, 0, 2880, 1704), 2.0, true);
    private static readonly ScreenArea B =
        new(new SnapRect(2880, 0, 4800, 1080), new SnapRect(2880, 0, 4800, 984), 1.0, false);
    private static readonly ScreenArea C =
        new(new SnapRect(0, 0, 2400, 1350), new SnapRect(0, 0, 2400, 1254), 1.75, true);

    private static readonly ScreenArea[] Two = { A, B };

    [Fact]
    public void Single_screen_multiplies_by_its_scale() =>
        Assert.Equal((175, 70), WidgetPlacement.ToPixels(100, 40, new[] { C }));

    [Fact]
    public void Point_on_a_second_monitor_uses_that_monitor_scale() =>
        Assert.Equal((3000, 100), WidgetPlacement.ToPixels(3000, 100, Two));

    [Fact]
    public void Point_on_no_monitor_uses_the_primary_scale() =>
        Assert.Equal((-1000, 200), WidgetPlacement.ToPixels(-500, 100, Two));

    [Fact]
    public void ToDips_inverts_ToPixels_on_each_screen()
    {
        var (px, py) = WidgetPlacement.ToPixels(400, 300, Two);
        Assert.Equal((800, 600), (px, py));
        Assert.Equal((400.0, 300.0), WidgetPlacement.ToDips(px, py, Two));
        Assert.Equal((3000.0, 100.0), WidgetPlacement.ToDips(3000, 100, Two));
    }

    [Fact]
    public void Clamp_keeps_part_of_the_widget_on_screen() =>
        Assert.Equal((4800 - 80, 0), WidgetPlacement.Clamp(9000, -50, Two, 80));

    [Fact]
    public void Clamp_leaves_a_visible_point_alone() =>
        Assert.Equal((1234, 567), WidgetPlacement.Clamp(1234, 567, Two, 80));

    [Fact]
    public void Empty_screen_list_uses_a_1080p_primary()
    {
        var none = Array.Empty<ScreenArea>();
        var p = WidgetPlacement.Primary(none);
        Assert.Equal(new SnapRect(0, 0, 1920, 1080), p.Bounds);
        Assert.Equal(1.0, p.Scale);
        Assert.True(p.IsPrimary);
        Assert.Equal((100, 40), WidgetPlacement.ToPixels(100, 40, none));
        Assert.Equal((1920 - 80, 1080 - 80), WidgetPlacement.Clamp(5000, 5000, none, 80));
    }

    [Fact]
    public void Primary_falls_back_to_the_first_screen_when_none_is_marked()
    {
        var first = B;
        var second = A with { IsPrimary = false };
        Assert.Equal(first, WidgetPlacement.Primary(new[] { first, second }));
    }
}
