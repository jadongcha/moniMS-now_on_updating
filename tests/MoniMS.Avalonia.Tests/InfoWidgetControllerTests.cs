using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Avalonia.Controls;
using MoniMS.Core.Localization;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Avalonia.Tests;

/// <summary>정보 위젯 창. 화면 없는 창에 가짜 플랫폼·테마를 붙이고, 설정은 임시 폴더에 저장한다.</summary>
public sealed class InfoWidgetControllerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-info-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;
    private readonly FakeTheme _theme = new();
    private readonly FakeWidgetPlatform _platform = new();
    private readonly FakeSystemMonitor _monitor = new();
    private readonly InfoWidgetViewModel _vm;
    private readonly List<InfoWidgetController> _controllers = [];

    public InfoWidgetControllerTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
        _vm = new InfoWidgetViewModel(_monitor);
    }

    public void Dispose()
    {
        foreach (var c in _controllers)
            c.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private InfoWidgetController Create(Action<WidgetLayout>? layout = null)
    {
        layout?.Invoke(_settings.Current.Widget);
        var c = new InfoWidgetController(_settings, _vm, _theme, _platform, NullLogger<InfoWidgetController>.Instance);
        _controllers.Add(c);
        return c;
    }

    private static IReadOnlyList<ScreenArea> Screens(Window window) => ScreenAreas.From(window.Screens);

    private static Color BrushColor(Window window, string key) =>
        Assert.IsAssignableFrom<ISolidColorBrush>(window.Resources[key]).Color;

    [AvaloniaFact]
    public void Initialize_shows_the_window_with_click_through()
    {
        var c = Create();

        c.Initialize();

        var window = Assert.IsType<InfoWidgetWindow>(c.Window);
        Assert.True(window.IsVisible);
        Assert.NotEmpty(_platform.Applied);
        Assert.Equal(InfoWidgetWindow.CardMargin, _platform.Applied[^1].Options.SnapInset);
        Assert.False(_platform.Applied[^1].Options.Activatable);
        Assert.True(_platform.ClickThrough[^1].Enabled);
        Assert.Same(_vm, window.DataContext);
    }

    [AvaloniaFact]
    public void Hidden_layout_hides_the_window()
    {
        var c = Create();
        c.Initialize();

        c.Update(l => l.Visible = false);

        Assert.False(c.Window!.IsVisible);

        c.Update(l => l.Visible = true);

        Assert.True(c.Window!.IsVisible);
    }

    [AvaloniaFact]
    public void Edit_mode_turns_click_through_off_and_raises_background_to_35_percent()
    {
        var c = Create(l => l.Opacity = 0.1);
        c.Initialize();
        Assert.Equal(Math.Round(255 * 0.1), BrushColor(c.Window!, "WidgetBackground").A);

        c.SetEditMode(true);

        Assert.True(c.IsEditMode);
        Assert.True(_vm.IsEditMode);
        Assert.False(_platform.ClickThrough[^1].Enabled);
        Assert.Equal(Math.Round(255 * 0.35), BrushColor(c.Window!, "WidgetBackground").A);

        c.SetEditMode(false);

        Assert.True(_platform.ClickThrough[^1].Enabled);
        Assert.Equal(Math.Round(255 * 0.1), BrushColor(c.Window!, "WidgetBackground").A);
    }

    [AvaloniaFact]
    public void First_run_places_the_widget_top_right_of_the_primary_work_area()
    {
        var c = Create();

        c.Initialize();

        var window = c.Window!;
        var primary = WidgetPlacement.Primary(Screens(window));
        var expectedX = primary.WorkArea.Right - (int)Math.Round((_vm.WindowWidth + 24) * primary.Scale);
        var expectedY = primary.WorkArea.Top + (int)Math.Round(24 * primary.Scale);
        Assert.Equal(new PixelPoint(expectedX, expectedY), window.Position);
    }

    [AvaloniaFact]
    public void Saved_position_from_wpf_is_restored()
    {
        var c = Create(l =>
        {
            l.Left = 100;
            l.Top = 50;
        });

        c.Initialize();

        var window = c.Window!;
        var screens = Screens(window);
        var (x, y) = WidgetPlacement.ToPixels(100, 50, screens);
        var expected = WidgetPlacement.Clamp(x, y, screens, (int)Math.Round(80 * WidgetPlacement.Primary(screens).Scale));
        Assert.Equal(new PixelPoint(expected.X, expected.Y), window.Position);
    }

    [AvaloniaFact]
    public void Saved_position_off_screen_is_clamped_back()
    {
        var c = Create(l =>
        {
            l.Left = 100000;
            l.Top = -100000;
        });

        c.Initialize();

        var window = c.Window!;
        var screens = Screens(window);
        var (x, y) = WidgetPlacement.ToPixels(100000, -100000, screens);
        var expected = WidgetPlacement.Clamp(x, y, screens, (int)Math.Round(80 * WidgetPlacement.Primary(screens).Scale));
        Assert.NotEqual((x, y), expected); // 정말 화면 밖이었다
        Assert.Equal(new PixelPoint(expected.X, expected.Y), window.Position);
    }

    [AvaloniaFact]
    public void Moved_by_user_saves_dip_position()
    {
        var c = Create(l =>
        {
            l.Left = 100;
            l.Top = 50;
        });
        c.Initialize();
        c.SetEditMode(true);
        var window = c.Window!;

        // 편집 모드에서 누르면 OS가 창을 옮긴다 (화면 없는 창은 움직이지 않으므로 위치를 직접 바꾼다).
        // 누르기만으로는 아무것도 저장하지 않고, 위치가 바뀌면 그 위치를 저장한다.
        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseUp(new Point(100, 100), MouseButton.Left);
        Assert.Equal(100, c.Layout.Left);
        window.Position = new PixelPoint(300, 200);
        c.SetEditMode(false); // 기다리던 저장을 바로 한다

        var (left, top) = WidgetPlacement.ToDips(300, 200, Screens(window));
        Assert.Equal(left, c.Layout.Left);
        Assert.Equal(top, c.Layout.Top);
        var saved = new SettingsStore(_settingsPath).Current.Widget;
        Assert.Equal(left, saved.Left);
        Assert.Equal(top, saved.Top);
    }

    [AvaloniaFact]
    public void Press_outside_edit_mode_does_not_move()
    {
        var c = Create(l =>
        {
            l.Left = 100;
            l.Top = 50;
            l.Opacity = 1;
        });
        c.Initialize();
        var window = c.Window!;
        window.Position = new PixelPoint(300, 200);

        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseUp(new Point(100, 100), MouseButton.Left);

        Assert.Equal(100, c.Layout.Left);
        Assert.Equal(50, c.Layout.Top);
    }

    [AvaloniaFact]
    public void Window_size_follows_WidgetSizing()
    {
        var c = Create(l =>
        {
            l.Width = 400;
            l.Height = 600;
            l.Scale = 1.5;
        });

        c.Initialize();

        var window = c.Window!;
        var screen = WidgetPlacement.Primary(Screens(window));
        var (w, h, scale) = WidgetSizing.Fit(400, 600, 1.5, screen.Bounds.Width, screen.Bounds.Height, screen.Scale);
        Assert.Equal(w, window.Width, 6);
        Assert.Equal(h, window.Height, 6);
        Assert.Equal(scale, _vm.ContentScale, 6);
        // 카드 내용은 같은 배율로 그린다
        var transform = Assert.IsType<ScaleTransform>(window.GetVisualDescendants().OfType<LayoutTransformControl>().Single().LayoutTransform);
        Assert.Equal(scale, transform.ScaleX, 6);
        Assert.Equal(scale, transform.ScaleY, 6);
    }

    [AvaloniaFact]
    public void Sections_render_with_their_templates()
    {
        var c = Create(l => l.Sections = [WidgetSection.System, WidgetSection.Cpu, WidgetSection.Disk, WidgetSection.Uptime]);
        c.Initialize();
        _monitor.Raise(new SystemSnapshot(new DateTimeOffset(2026, 11, 9, 8, 30, 0, TimeSpan.Zero), 42, 8UL << 30, 16UL << 30,
            null, null, [new DiskUsage("C:", "OS", 100UL << 30, 75UL << 30)], null, TimeSpan.FromHours(26), [], false));
        Dispatcher.UIThread.RunJobs();
        var window = c.Window!;
        window.UpdateLayout();

        var texts = window.GetVisualDescendants().OfType<OutlinedText>().Select(t => t.Text).ToList();
        Assert.Contains(Localizer.Instance["Widget.Caption.Build"], texts);
        Assert.Contains(Localizer.Instance["Widget.Caption.Drive"], texts);
        Assert.Contains("42%", texts);
        Assert.Contains("PC", texts); // 컴퓨터 이름
        // 디스크 막대는 사용률만큼 가로로 줄어든다 (25 GB / 100 GB)
        var bar = window.GetVisualDescendants().OfType<Border>().Single(b => b.RenderTransform is ScaleTransform);
        Assert.Equal(0.25, ((ScaleTransform)bar.RenderTransform!).ScaleX, 6);
        // 온도를 모르면 온도 줄이 접힌다
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<OutlinedText>(), t => t.Text is null && t.IsVisible);
    }

    [AvaloniaFact]
    public void Style_and_font_are_applied()
    {
        var c = Create(l =>
        {
            l.Style = WidgetStyle.Light;
            l.Opacity = 1;
            l.FontFamily = "Consolas";
            l.AccentColor = "#112233";
        });

        c.Initialize();

        var window = c.Window!;
        Assert.Equal(Color.Parse("#FFF8FAFC"), BrushColor(window, "WidgetBackground"));
        Assert.Equal(Color.Parse("#0F172A"), BrushColor(window, "WidgetForeground"));
        Assert.Equal(Color.Parse("#112233"), BrushColor(window, "WidgetAccent"));
        Assert.Equal(Color.FromArgb(0x40, 0x11, 0x22, 0x33), BrushColor(window, "WidgetAccentFill"));
        Assert.Equal(0.0, window.Resources["WidgetOutlineThickness"]);
        Assert.Equal("Consolas", window.FontFamily.Name);

        // 글꼴을 비우면 내장 글꼴, 유리 스타일은 글자 테두리를 둘러 읽기 쉽게
        c.Update(l =>
        {
            l.FontFamily = null;
            l.Style = WidgetStyle.Glass;
        });

        Assert.Equal(new FontFamily(Program.MonoFont).Name, window.FontFamily.Name);
        Assert.Equal(1.2, window.Resources["WidgetOutlineThickness"]);
        Assert.Equal(Color.Parse("#66000000"), BrushColor(window, "WidgetBackground"));
    }

    [AvaloniaFact]
    public void Accent_change_restyles_the_window()
    {
        var c = Create(l => l.AccentColor = null);
        c.Initialize();
        Assert.Equal(Color.FromRgb(0x00, 0x78, 0xD4), BrushColor(c.Window!, "WidgetAccent"));

        _theme.Accent = new Rgb(0xAA, 0x10, 0x20);
        _theme.RaiseAccentChanged();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(Color.FromRgb(0xAA, 0x10, 0x20), BrushColor(c.Window!, "WidgetAccent"));
    }

    [AvaloniaFact]
    public void Desktop_restart_recreates_the_window_once()
    {
        var c = Create();
        c.Initialize();
        var old = c.Window!;
        var oldClosed = false;
        old.Closed += (_, _) => oldClosed = true;

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();

        var current = c.Window;
        Assert.NotNull(current);
        Assert.NotSame(old, current);
        Assert.True(oldClosed);
        Assert.True(current.IsVisible);
        Assert.Single(_platform.Forgotten);

        // 우리가 닫은 예전 창을 "예기치 않게 닫힘"으로 보고 또 만들지 않는다
        Dispatcher.UIThread.RunJobs();
        Assert.Same(current, c.Window);
    }

    [AvaloniaFact]
    public async Task Unexpected_close_recreates_the_window_later()
    {
        var c = Create();
        c.RecreateDelay = TimeSpan.FromMilliseconds(20);
        c.Initialize();
        var old = c.Window!;

        old.Close();
        Assert.Null(c.Window);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (c.Window is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.NotNull(c.Window);
        Assert.NotSame(old, c.Window);
        Assert.True(c.Window.IsVisible);
    }

    [AvaloniaFact]
    public void Dispose_closes_the_window_and_unsubscribes()
    {
        var c = Create();
        c.Initialize();
        var window = c.Window!;
        var closed = false;
        window.Closed += (_, _) => closed = true;

        c.Dispose();

        Assert.True(closed);
        Assert.Null(c.Window);
        Assert.Single(_platform.Forgotten); // 닫힌 창의 OS 상태도 지운다
        Assert.Equal(0, _theme.AccentSubscribers);
        Assert.Equal(0, _platform.DesktopRestartedSubscribers);

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(c.Window);
    }
}
