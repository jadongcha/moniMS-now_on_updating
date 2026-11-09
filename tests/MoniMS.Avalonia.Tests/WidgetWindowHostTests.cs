using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Tests;

/// <summary>위젯 창과 OS 창 기능 사이의 연결. 화면 없는 창에 가짜 플랫폼을 붙여 호출 순서를 본다.</summary>
public sealed class WidgetWindowHostTests : IDisposable
{
    private static readonly WidgetWindowOptions Options = new(Activatable: false, SnapInset: 8);
    private readonly FakeWidgetPlatform _platform = new();
    private readonly ListLogger<WidgetWindowHostTests> _logger = new();
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var window in _windows)
            window.Close();
    }

    private (Window Window, WidgetWindowHost Host) Create()
    {
        var window = new Window { Width = 100, Height = 100 };
        _windows.Add(window);
        return (window, new WidgetWindowHost(window, _platform, Options, _logger));
    }

    [AvaloniaFact]
    public void Apply_runs_on_every_open()
    {
        var (window, _) = Create();

        window.Show();
        window.Hide();
        window.Show();

        Assert.Equal(2, _platform.Applied.Count);
        Assert.All(_platform.Applied, a => Assert.Same(Options, a.Options));
    }

    [AvaloniaFact]
    public void Click_through_is_reapplied_after_apply()
    {
        var (window, host) = Create();
        host.ClickThrough = true;

        window.Show();

        // 창이 열릴 때 Apply가 확장 스타일을 다시 쓰므로 그 뒤에 클릭 통과를 다시 건다
        Assert.Equal(["Apply", "ClickThrough:True"], _platform.Calls.TakeLast(2));
        Assert.True(host.ClickThrough);
    }

    [AvaloniaFact]
    public void Click_through_change_is_applied_immediately()
    {
        var (window, host) = Create();
        window.Show();

        host.ClickThrough = true;
        host.ClickThrough = false;

        Assert.Equal(["ClickThrough:True", "ClickThrough:False"], _platform.Calls.TakeLast(2));
    }

    [AvaloniaFact]
    public void Closing_forgets_the_window()
    {
        var (window, host) = Create();
        window.Show();
        var handle = host.Handle;

        window.Close();

        Assert.Equal([handle], _platform.Forgotten);
    }

    [AvaloniaFact]
    public void Platform_failure_is_logged_and_does_not_throw()
    {
        var (window, host) = Create();
        _platform.Throw = true;
        _platform.Occluded = true;

        window.Show();
        host.ClickThrough = true;
        var occluded = host.IsOccluded();
        window.Close();

        Assert.False(occluded);
        Assert.True(host.ClickThrough);
        // Apply, 다시 건 클릭 통과, 클릭 통과, 가려짐, Forget
        Assert.True(_logger.Warnings >= 5, $"warnings: {_logger.Warnings}");
    }

    [AvaloniaFact]
    public void Empty_screen_list_gives_the_default_primary()
    {
        var screens = ScreenAreas.From(null);

        Assert.Empty(screens);
        var primary = WidgetPlacement.Primary(screens);
        Assert.Equal(new SnapRect(0, 0, 1920, 1080), primary.Bounds);
        Assert.Equal(new SnapRect(0, 0, 1920, 1080), primary.WorkArea);
        Assert.Equal(1, primary.Scale);
        Assert.True(primary.IsPrimary);
    }

    [AvaloniaFact]
    public void Screens_keep_pixels_and_scaling()
    {
        var (window, _) = Create();
        window.Show();

        var all = window.Screens.All;
        var areas = ScreenAreas.From(window.Screens);

        Assert.Equal(all.Count, areas.Count);
        for (var i = 0; i < all.Count; i++)
        {
            var s = all[i];
            Assert.Equal(new SnapRect(s.Bounds.X, s.Bounds.Y, s.Bounds.Right, s.Bounds.Bottom), areas[i].Bounds);
            Assert.Equal(new SnapRect(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Right, s.WorkingArea.Bottom), areas[i].WorkArea);
            Assert.Equal(s.Scaling, areas[i].Scale);
            Assert.Equal(s.IsPrimary, areas[i].IsPrimary);
        }
    }
}
