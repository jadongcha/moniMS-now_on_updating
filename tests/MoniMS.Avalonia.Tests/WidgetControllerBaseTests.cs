using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Tests;

/// <summary>창 하나를 만드는 가장 작은 파생 클래스.</summary>
internal sealed class TestWidgetController(FakeWidgetPlatform platform, FakeTheme theme)
    : WidgetControllerBase<Window>(platform, theme, new WidgetWindowOptions(false), NullLogger.Instance)
{
    public int Applies { get; private set; }
    public int Gone { get; private set; }
    public Window? Current => Window;

    protected override Window CreateWindowCore() => new() { Width = 100, Height = 100 };

    protected override void ApplyToWindow()
    {
        if (!IsInitialized)
            return;
        Applies++;
        var window = EnsureWindow();
        if (!window.IsVisible)
            window.Show();
    }

    protected override void OnWindowGone() => Gone++;

    public void Place(double left, double top) => PlaceWindow(left, top);
}

public sealed class WidgetControllerBaseTests
{
    private readonly FakeWidgetPlatform _platform = new();
    private readonly FakeTheme _theme = new();

    private TestWidgetController Create() => new(_platform, _theme) { RecreateDelay = TimeSpan.FromMilliseconds(1) };

    /// <summary>조건이 될 때까지 UI 작업을 돌린다.</summary>
    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Nothing_is_created_before_Initialize()
    {
        using var c = Create();

        _theme.RaiseAccentChanged();
        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(c.Current);
        Assert.Equal(0, c.Applies);

        c.Initialize();

        Assert.NotNull(c.Current);
        Assert.Equal(1, c.Applies);
    }

    [AvaloniaFact]
    public async Task Unexpected_close_recreates_the_window_after_the_delay()
    {
        using var c = Create();
        c.Initialize();
        var old = c.Current!;

        old.Close();

        Assert.Null(c.Current);
        Assert.Equal(1, c.Gone);
        await WaitFor(() => c.Current is not null);
        Assert.NotNull(c.Current);
        Assert.NotSame(old, c.Current);
        Assert.True(c.Current.IsVisible);
        Assert.Equal(1, c.Gone);
    }

    [AvaloniaFact]
    public async Task Desktop_restart_replaces_the_window_once()
    {
        using var c = Create();
        c.Initialize();
        var old = c.Current!;

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();

        var current = c.Current;
        Assert.NotNull(current);
        Assert.NotSame(old, current);
        Assert.Equal(1, c.Gone);

        // 우리가 닫은 예전 창을 "예기치 않게 닫힘"으로 보고 또 만들지 않는다
        await Task.Delay(30);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(current, c.Current);
        Assert.Equal(2, c.Applies);
    }

    [AvaloniaFact]
    public async Task App_shutdown_close_does_not_recreate()
    {
        using var c = Create();
        c.Initialize();
        var window = c.Current!;

        // 앱이 끝나면서 닫히는 창 (Closing에 ApplicationShutdown 사유가 온다)
        var closing = typeof(Window).GetMethod("CloseCore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(closing);
        closing.Invoke(window, [WindowCloseReason.ApplicationShutdown, true, true]);

        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(c.Current);
        Assert.Equal(1, c.Applies);
    }

    [AvaloniaFact]
    public void Accent_change_reapplies_the_window()
    {
        using var c = Create();
        c.Initialize();

        _theme.RaiseAccentChanged();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, c.Applies);
    }

    [AvaloniaFact]
    public void Dispose_unsubscribes_and_closes()
    {
        var c = Create();
        c.Initialize();
        var window = c.Current!;
        Assert.Equal(1, _theme.AccentSubscribers);
        Assert.Equal(1, _platform.DesktopRestartedSubscribers);

        c.Dispose();

        Assert.Equal(0, _theme.AccentSubscribers);
        Assert.Equal(0, _platform.DesktopRestartedSubscribers);
        Assert.Null(c.Current);
        Assert.False(window.IsVisible);
        Assert.Equal(1, c.Gone);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(c.Current); // 닫힘을 예기치 않은 것으로 보고 다시 만들지 않는다
    }

    [AvaloniaFact]
    public void PlaceWindow_keeps_part_of_the_window_on_screen()
    {
        using var c = Create();
        var screen = new ScreenArea(new SnapRect(0, 0, 2000, 1000), new SnapRect(0, 0, 2000, 1000), 2, true);
        c.ScreensOverride = () => [screen];
        c.Initialize();

        c.Place(5000, 5000);

        // 80 DIP x 배율 2 = 160 픽셀이 남는다
        Assert.Equal(new PixelPoint(2000 - 160, 1000 - 160), c.Current!.Position);

        c.Place(100, 50);

        Assert.Equal(new PixelPoint(200, 100), c.Current.Position);
    }
}
