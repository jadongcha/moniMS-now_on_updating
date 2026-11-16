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
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>음악 위젯 창과 컨트롤러. 화면 없는 창에 가짜 플랫폼·미디어·음량을 붙이고, 설정은 임시 폴더에 둔다.</summary>
public sealed class MediaWidgetWindowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-mw-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;
    private readonly FakeMedia _media = new();
    private readonly FakeVolume _volume = new();
    private readonly FakeCapabilities _caps = new();
    private readonly FakeTheme _theme = new();
    private readonly FakeWidgetPlatform _platform = new();
    private readonly List<MediaWidgetController> _controllers = [];

    public MediaWidgetWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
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

    /// <summary>1920×1080 @100% 주 화면 하나 (작업 영역은 아래 작업 표시줄 40 px을 뺀 것).</summary>
    private static IReadOnlyList<ScreenArea> Screen() =>
        [new ScreenArea(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1040), 1, true)];

    private MediaWidgetController Create(Action<MediaWidgetLayout>? layout = null, Func<IReadOnlyList<ScreenArea>>? screens = null)
    {
        _settings.Current.MediaWidget.Visible = true;
        layout?.Invoke(_settings.Current.MediaWidget);
        var c = new MediaWidgetController(_settings, _theme, new MediaWidgetViewModel(_media, _volume), _platform, _caps,
            NullLogger<MediaWidgetController>.Instance)
        {
            ScreensOverride = screens ?? Screen,
            RecreateDelay = TimeSpan.FromMilliseconds(1),
        };
        _controllers.Add(c);
        return c;
    }

    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    private static NowPlaying Song(bool canSeek = true) =>
        new("s1", new MediaAppInfo("Spotify", ["spotify"]), "Song", "Artist", "Album",
            IsPlaying: false, CanPlayPause: true, CanNext: true, CanPrevious: true, CanSeek: canSeek,
            Position: TimeSpan.FromSeconds(100), Duration: TimeSpan.FromSeconds(200),
            PositionUpdatedAt: DateTimeOffset.Now, PlaybackRate: 1, Thumbnail: null);

    private static Color BrushColor(Window window, string key) => ((ISolidColorBrush)window.Resources[key]!).Color;

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    [AvaloniaFact]
    public void Hidden_layout_creates_no_window_and_does_not_watch_media()
    {
        var c = Create(l => l.Visible = false);

        c.Initialize();
        c.SetEditMode(true);

        Assert.Null(c.CurrentWindow);
        Assert.Equal(0, _media.Acquired);
    }

    [AvaloniaFact]
    public void Showing_places_the_first_run_window_at_the_bottom_right()
    {
        var c = Create();
        Assert.True(double.IsNaN(c.Layout.Left));

        c.Initialize();

        var window = c.CurrentWindow!;
        Assert.True(window.IsVisible);
        // 작업 영역 오른쪽 아래, 24 DIP 여백
        Assert.Equal(new PixelPoint(1920 - 360 - 24, 1040 - 160 - 24), window.Position);
        var saved = Reload().MediaWidget;
        Assert.Equal(1920 - 360 - 24, saved.Left, 6);
        Assert.Equal(1040 - 160 - 24, saved.Top, 6);
        Assert.Equal(360, window.Width, 6);
        Assert.Equal(160, window.Height, 6);
    }

    [AvaloniaFact]
    public void Saved_position_from_wpf_is_restored()
    {
        // 2880×1800 @175% 주 화면: 설정 파일의 DIP에 배율을 곱한 픽셀 위치여야 한다
        IReadOnlyList<ScreenArea> screens =
            [new ScreenArea(new SnapRect(0, 0, 2880, 1800), new SnapRect(0, 0, 2880, 1760), 1.75, true)];
        var c = Create(l =>
        {
            l.Left = 372.57;
            l.Top = 12.57;
            l.Width = 400;
            l.Height = 200;
        }, () => screens);

        c.Initialize();

        var expected = WidgetPlacement.ToPixels(372.57, 12.57, screens);
        var window = c.CurrentWindow!;
        Assert.Equal(new PixelPoint(expected.X, expected.Y), window.Position);
        Assert.InRange(window.Position.X, 651, 653);
        Assert.Equal(400, window.Width, 6);
        Assert.Equal(200, window.Height, 6);
    }

    [AvaloniaFact]
    public void Hiding_stops_watching_media()
    {
        var c = Create();
        c.Initialize();
        Assert.Equal(1, _media.Acquired);

        c.Update(l => l.Visible = false);

        Assert.Equal(1, _media.Released);
        Assert.False(c.CurrentWindow!.IsVisible);

        c.Update(l => l.Visible = true);

        Assert.Equal(2, _media.Acquired);
        Assert.True(c.CurrentWindow!.IsVisible);
    }

    [AvaloniaFact]
    public void Unsupported_platform_never_shows_the_widget()
    {
        _caps.SupportsMediaSessions = false;
        var c = Create();

        c.Initialize();
        c.Update(l => l.Opacity = 0.5);

        Assert.Null(c.CurrentWindow);
        Assert.Equal(0, _media.Acquired);
    }

    [AvaloniaFact]
    public void Moving_saves_dips()
    {
        var c = Create(l =>
        {
            l.Left = 100;
            l.Top = 50;
        });
        c.Initialize();
        c.SetEditMode(true);
        var window = c.CurrentWindow!;
        window.Width = 400;
        window.Height = 200;
        window.UpdateLayout();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        // 편집 모드에서 OS가 창을 옮긴다 (화면 없는 창은 끌기로 움직이지 않으므로 위치를 직접 바꾼다).
        // 레이아웃은 바로 따라가고 설정 파일은 나중에 쓴다.
        window.Position = new PixelPoint(300, 200);

        var (left, top) = WidgetPlacement.ToDips(300, 200, Screen());
        Assert.Equal(left, c.Layout.Left, 6);
        Assert.Equal(top, c.Layout.Top, 6);
        Assert.Equal(400, c.Layout.Width, 6);
        Assert.Equal(200, c.Layout.Height, 6);
        Assert.Equal(0, raised);

        // 편집 모드를 끄면 기다리던 저장을 바로 하고, 창은 옮긴 자리·크기 그대로
        c.SetEditMode(false);
        var saved = Reload().MediaWidget;
        Assert.Equal(left, saved.Left, 6);
        Assert.Equal(top, saved.Top, 6);
        Assert.Equal(400, saved.Width, 6);
        Assert.Equal(200, saved.Height, 6);
        Assert.Equal(new PixelPoint(300, 200), window.Position);
        Assert.Equal(400, window.Width, 6);
    }

    [AvaloniaFact]
    public void Widget_is_pinned_without_click_through_or_activation()
    {
        var c = Create();

        c.Initialize();
        c.SetEditMode(true);
        c.SetEditMode(false);

        Assert.NotEmpty(_platform.Applied);
        Assert.False(_platform.Applied[^1].Options.Activatable);
        Assert.NotEmpty(_platform.ClickThrough);
        Assert.All(_platform.ClickThrough, call => Assert.False(call.Enabled));
    }

    [AvaloniaFact]
    public void Recreating_the_window_keeps_acquire_and_release_balanced()
    {
        var c = Create();
        c.Initialize();
        var old = c.CurrentWindow!;
        Assert.Equal(1, _media.Acquired - _media.Released);

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();

        var fresh = c.CurrentWindow!;
        Assert.NotSame(old, fresh);
        Assert.True(fresh.IsVisible);
        Assert.Equal(2, _media.Acquired);
        Assert.Equal(1, _media.Acquired - _media.Released);

        // 우리가 닫지 않았는데 닫힌 경우도 같다
        fresh.Close();
        Assert.Equal(2, _media.Released);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (c.CurrentWindow is null && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(5);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.NotNull(c.CurrentWindow);
        Assert.Equal(1, _media.Acquired - _media.Released);
    }

    [AvaloniaTheory]
    [InlineData(WidgetStyle.Dark, "#FF1F2023", "#33FFFFFF", "#FFF3F4F6", "#FF9AA1AC")]
    [InlineData(WidgetStyle.Light, "#FFF9FAFB", "#1F000000", "#FF1A1A1A", "#FF5F6672")]
    [InlineData(WidgetStyle.Glass, "#66000000", "#40FFFFFF", "#FFFFFFFF", "#FFD6DCE5")]
    public void Style_table_matches_wpf(WidgetStyle style, string background, string border, string text, string subtle)
    {
        var c = Create(l =>
        {
            l.Style = style;
            l.Opacity = 1;
        });

        c.Initialize();

        var window = c.CurrentWindow!;
        Assert.Equal(Color.Parse(background), BrushColor(window, "MwBackground"));
        Assert.Equal(Color.Parse(border), BrushColor(window, "MwBorder"));
        Assert.Equal(Color.Parse(text), BrushColor(window, "MwText"));
        Assert.Equal(Color.Parse(subtle), BrushColor(window, "MwSubtle"));
    }

    [AvaloniaFact]
    public void Background_opacity_scales_only_the_background()
    {
        var c = Create(l => l.Opacity = 0.5);

        c.Initialize();

        var window = c.CurrentWindow!;
        Assert.InRange(BrushColor(window, "MwBackground").A, 127, 128);
        Assert.Equal(0xFF, BrushColor(window, "MwText").A);
        // 테두리는 30% 밑으로 흐려지지 않는다
        c.Update(l => l.Opacity = 0);
        Assert.Equal(1, BrushColor(window, "MwBackground").A);
        Assert.InRange(BrushColor(window, "MwBorder").A, 15, 16);
    }

    [AvaloniaFact]
    public void Light_accent_gets_black_text()
    {
        var c = Create(l => l.AccentColor = "#FFFF00");
        c.Initialize();
        var window = c.CurrentWindow!;

        Assert.Equal(Color.Parse("#FFFF00"), BrushColor(window, "MwAccent"));
        Assert.Equal(Colors.Black, BrushColor(window, "MwOnAccent"));

        c.Update(l => l.AccentColor = "#0000FF");

        Assert.Equal(Colors.White, BrushColor(window, "MwOnAccent"));

        // 형식이 틀리면 시스템 강조색
        c.Update(l => l.AccentColor = "nope");

        Assert.Equal(Color.FromRgb(0x00, 0x78, 0xD4), BrushColor(window, "MwAccent"));
    }

    [AvaloniaFact]
    public void Wheel_changes_the_volume_but_not_in_edit_mode()
    {
        _volume.System = new VolumeState(0.5f, false);
        var c = Create(l => l.VolumeTarget = MediaVolumeTarget.System);
        c.Initialize();
        var window = c.CurrentWindow!;
        window.UpdateLayout();
        var vm = (MediaWidgetViewModel)window.DataContext!;
        Assert.Equal(50, vm.VolumeLevel);

        window.MouseWheel(new Point(180, 40), new Vector(0, 1));

        Assert.Equal(52, vm.VolumeLevel);
        Assert.Equal("System 0.52", _volume.Sets[^1]);

        window.MouseWheel(new Point(180, 40), new Vector(0, -2));

        Assert.Equal(48, vm.VolumeLevel);

        c.SetEditMode(true);
        window.MouseWheel(new Point(180, 40), new Vector(0, 1));

        Assert.Equal(48, vm.VolumeLevel);
    }

    [AvaloniaFact]
    public void Edit_overlay_covers_the_buttons()
    {
        _media.Current = Song();
        var c = Create();
        c.Initialize();
        var window = c.CurrentWindow!;
        window.UpdateLayout();
        var vm = (MediaWidgetViewModel)window.DataContext!;
        var play = window.GetVisualDescendants().OfType<Button>().First(b => ReferenceEquals(b.Command, vm.PlayPauseCommand));
        var point = CenterOf(play, window);

        // 편집 모드가 아니면 눌린다
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Equal(1, _media.PlayPauses);

        c.SetEditMode(true);
        window.UpdateLayout();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Assert.Equal(1, _media.PlayPauses); // 덮개가 막아서 늘지 않는다
    }

    [AvaloniaFact]
    public void Pressing_and_dragging_the_time_bar_seeks_once()
    {
        _media.Current = Song();
        var c = Create();
        c.Initialize();
        var window = c.CurrentWindow!;
        window.UpdateLayout();
        var bar = window.FindControl<Slider>("SeekBar")!;
        Assert.True(bar.IsEffectivelyVisible);
        Assert.True(bar.IsEnabled);
        var from = bar.TranslatePoint(new Point(bar.Bounds.Width * 0.25, bar.Bounds.Height / 2), window)!.Value;
        var to = bar.TranslatePoint(new Point(bar.Bounds.Width * 0.75, bar.Bounds.Height / 2), window)!.Value;

        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to);
        Assert.Empty(_media.SeekCalls); // 누르고 있는 동안은 옮기지 않는다

        window.MouseUp(to, MouseButton.Left);

        var seek = Assert.Single(_media.SeekCalls);
        Assert.InRange(seek.TotalSeconds, 130, 170);
    }

    [AvaloniaFact]
    public void Entering_the_widget_rereads_the_volume()
    {
        _volume.System = new VolumeState(0.3f, false);
        var c = Create(l => l.VolumeTarget = MediaVolumeTarget.System);
        c.Initialize();
        var window = c.CurrentWindow!;
        window.UpdateLayout();
        var vm = (MediaWidgetViewModel)window.DataContext!;
        Assert.Equal(30, vm.VolumeLevel);

        _volume.System = new VolumeState(0.8f, false);
        window.MouseMove(new Point(180, 80));

        Assert.Equal(80, vm.VolumeLevel);
    }
}
