using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>사진/GIF 위젯 창. 화면 없는 창에 가짜 플랫폼·테마를 붙이고, 설정과 이미지는 임시 폴더에 둔다.</summary>
public sealed class ImageWidgetControllerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-imgw-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;
    private readonly ImageStore _store;
    private readonly TestImages _images = new();
    private readonly FakeTheme _theme = new();
    private readonly FakeWidgetPlatform _platform = new();
    private readonly List<ImageWidgetController> _controllers = [];

    public ImageWidgetControllerTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
        _store = new ImageStore(Path.Combine(_dir, "images"));
    }

    public void Dispose()
    {
        foreach (var c in _controllers)
            c.Dispose();
        _images.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private ImageWidgetController Create(Action<ImageWidgetLayout>? layout = null)
    {
        layout?.Invoke(_settings.Current.ImageWidget);
        var c = new ImageWidgetController(_settings, _store, TestLoaders.Create(), _theme, _platform,
            NullLogger<ImageWidgetController>.Instance);
        _controllers.Add(c);
        return c;
    }

    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    private static IReadOnlyList<ScreenArea> Screens(Window window) => ScreenAreas.From(window.Screens);

    /// <summary>1280×720 @100% 주 화면 하나 (작업 영역은 아래 작업 표시줄 40 px을 뺀 것).</summary>
    private static IReadOnlyList<ScreenArea> SmallScreen() =>
        [new ScreenArea(new SnapRect(0, 0, 1280, 720), new SnapRect(0, 0, 1280, 680), 1, true)];

    private static async Task Loaded(ImageWidgetController c)
    {
        if (c.PendingLoad is { } load)
            await load;
        Dispatcher.UIThread.RunJobs();
    }

    private string Gif() => _images.Gif(4, 2,
        new GifFrame(0, 0, 4, 2, 0, DelayCs: 10),
        new GifFrame(0, 0, 4, 2, 1, DelayCs: 30));

    [AvaloniaFact]
    public void No_image_keeps_the_window_hidden()
    {
        var c = Create();

        c.Initialize();

        var window = Assert.IsType<ImageWidgetWindow>(c.Window);
        Assert.False(window.IsVisible);
        Assert.Null(c.PendingLoad);
        Assert.Equal(0, window.AspectRatio);
    }

    [AvaloniaFact]
    public async Task SetImage_shows_the_window_after_loading()
    {
        var c = Create();
        c.Initialize();

        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);

        var window = c.Window!;
        Assert.True(window.IsVisible);
        Assert.Equal(2.0, window.AspectRatio, 6);
        Assert.Null(c.Error);
        Assert.NotEmpty(_platform.Applied);
        Assert.False(_platform.Applied[^1].Options.Activatable);
        Assert.True(_platform.ClickThrough[^1].Enabled); // 편집 모드가 아니면 클릭 통과
        Assert.Equal(c.Layout.Width, window.Width, 6);
        Assert.Equal(c.Layout.Height, window.Height, 6);

        c.SetEditMode(true);

        Assert.False(_platform.ClickThrough[^1].Enabled);

        c.RemoveImage();

        Assert.False(window.IsVisible);
        Assert.Equal(0, window.AspectRatio);
    }

    [AvaloniaFact]
    public async Task SetImage_fits_to_the_primary_work_area()
    {
        var c = Create(l => l.Width = 2000);
        c.ScreensOverride = SmallScreen;
        c.Initialize();

        Assert.True(c.SetImage(_images.Png(400, 100, SKColors.Blue)));
        await Loaded(c);

        Assert.True(c.Layout.Width <= 1280 * 0.6 + 0.001, $"width {c.Layout.Width}");
        Assert.True(c.Layout.Height <= 680 * 0.6 + 0.001, $"height {c.Layout.Height}");
        Assert.Equal(1280 * 0.6, c.Layout.Width, 6);
        Assert.Equal(4.0, c.Layout.Width / c.Layout.Height, 6);
    }

    [AvaloniaFact]
    public void Fit_without_screens_uses_1080p()
    {
        var c = Create(l => l.Width = 5000);
        c.ScreensOverride = () => [];

        Assert.True(c.SetImage(_images.Png(100, 100, SKColors.Blue)));

        Assert.Equal(1080 * 0.6, c.Layout.Height, 6);
    }

    [AvaloniaFact]
    public async Task Image_change_during_load_keeps_the_latest()
    {
        var c = Create();
        c.Initialize();
        var discarded = new List<LoadedImage>();
        c.LoadDiscarded += (_, image) => discarded.Add(image);

        // GIF는 보관함 밖에 두고 경로만 바꾼다. SetImage로 넣으면 PNG로 바꿀 때 보관함 정리가 읽는 중인 GIF 복사본을
        // 지워서 불러오기가 null로 끝날 수 있다 (그래도 버려지지만 이 테스트는 늦게 끝난 결과의 해제를 본다).
        var gifPath = _images.Gif(600, 600, Enumerable.Range(0, 30).Select(i => new GifFrame(0, 0, 600, 600, i % 3)).ToArray());
        c.Update(l => l.ImagePath = gifPath);
        var first = c.PendingLoad!;
        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        var second = c.PendingLoad!;
        Assert.NotSame(first, second);
        await first;
        await second;
        Dispatcher.UIThread.RunJobs();

        var window = c.Window!;
        Assert.True(window.IsVisible);
        Assert.Equal(2.0, window.AspectRatio, 6); // PNG
        Assert.False(window.IsAnimating);
        var gif = Assert.Single(discarded);
        Assert.True(gif.IsAnimated);
        Assert.True(ImageWidgetWindowTests.IsDisposed(gif.First));
    }

    [AvaloniaFact]
    public async Task Broken_stored_file_sets_the_error_and_hides()
    {
        var junk = Path.Combine(_dir, "broken.png");
        File.WriteAllText(junk, "not an image");
        var c = Create(l =>
        {
            l.ImagePath = junk;
            l.ImageName = "holiday.png";
            l.Visible = true;
        });
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        c.Initialize();
        await Loaded(c);

        Assert.Equal(Localizer.Instance.Format("Image.Error.LoadFailed", "holiday.png"), c.Error);
        Assert.False(c.Window!.IsVisible);
        Assert.True(raised >= 1);
    }

    [AvaloniaFact]
    public async Task Saved_size_follows_the_image_aspect()
    {
        var path = _store.Import(_images.Png(200, 100, SKColors.Blue));
        var c = Create(l =>
        {
            l.ImagePath = path;
            l.Width = 300;
            l.Height = 300;
            l.Left = 10;
            l.Top = 10;
        });

        c.Initialize();
        await Loaded(c);

        Assert.Equal(150, c.Layout.Height, 6);
        Assert.Equal(150, Reload().ImageWidget.Height, 6);
        Assert.Equal(150, c.Window!.Height, 6);
    }

    [AvaloniaFact]
    public async Task Session_lock_pauses_the_animation()
    {
        var c = Create();
        c.Initialize();
        Assert.True(c.SetImage(Gif()));
        await Loaded(c);
        var window = c.Window!;
        Assert.True(window.IsAnimating);

        // SystemEvents 스레드에서 온다
        await Task.Run(() => _platform.RaiseSessionLock(true));
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.IsAnimating);

        await Task.Run(() => _platform.RaiseSessionLock(false));
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.IsAnimating);
    }

    [AvaloniaFact]
    public async Task Moved_or_resized_saves_dip_bounds()
    {
        var c = Create(l =>
        {
            l.Left = 100;
            l.Top = 50;
        });
        c.Initialize();
        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);
        c.SetEditMode(true);
        var window = c.Window!;
        window.Width = 400;
        window.Height = 200;
        window.UpdateLayout();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        // 편집 모드에서 OS가 창을 옮긴다 (화면 없는 창은 끌기로 움직이지 않으므로 위치를 직접 바꾼다).
        // 레이아웃은 바로 따라가고, 설정 파일은 잠시 뒤 한 번 쓴다.
        window.Position = new PixelPoint(300, 200);
        var (left, top) = WidgetPlacement.ToDips(300, 200, Screens(window));
        Assert.Equal(left, c.Layout.Left);
        Assert.Equal(0, raised);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (raised == 0 && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }

        var saved = Reload().ImageWidget;
        Assert.Equal(left, saved.Left);
        Assert.Equal(top, saved.Top);
        Assert.Equal(400, saved.Width, 6);
        Assert.Equal(200, saved.Height, 6);
        Assert.Equal(1, raised);
    }

    [AvaloniaFact]
    public async Task Positions_round_trip_at_175_percent()
    {
        var path = _store.Import(_images.Png(200, 100, SKColors.Blue));
        var c = Create(l =>
        {
            l.ImagePath = path;
            l.Visible = true;
            l.Left = 372.57;
            l.Top = 12.57;
            l.Width = 400;
            l.Height = 200;
        });
        // 2880×1800 @175% 주 화면: 배율 1.0 화면에서는 DIP와 픽셀을 섞어 써도 드러나지 않는다
        IReadOnlyList<ScreenArea> screens =
            [new ScreenArea(new SnapRect(0, 0, 2880, 1800), new SnapRect(0, 0, 2880, 1760), 1.75, true)];
        c.ScreensOverride = () => screens;

        c.Initialize();
        await Loaded(c);
        var window = c.Window!;

        // 창 위치는 DIP × 1.75 픽셀이어야 한다 (≈ 652, 22)
        var expected = WidgetPlacement.ToPixels(372.57, 12.57, screens);
        Assert.Equal(new PixelPoint(expected.X, expected.Y), window.Position);
        Assert.InRange(window.Position.X, 651, 653);
        Assert.InRange(window.Position.Y, 21, 23);

        // 편집 모드에서 OS가 창을 오른쪽 아래로 175 px(= 100 DIP) 옮기고 바로 편집 모드를 끈다: 창은 그 자리에 남는다
        c.SetEditMode(true);
        var dropped = new PixelPoint(expected.X + 175, expected.Y + 175);
        window.Position = dropped;
        c.SetEditMode(false);
        Assert.Equal(dropped, window.Position);

        // 위치는 픽셀을 정수로 반올림하므로 DIP로 되돌리면 최대 0.5/1.75 DIP 어긋난다. 허용 오차는 1.0 DIP.
        // 픽셀을 DIP로 잘못 저장하면 1.75배로 크게 어긋나 잡힌다.
        var saved = Reload().ImageWidget;
        Assert.Equal(472.57, saved.Left, 1.0);
        Assert.Equal(112.57, saved.Top, 1.0);
        // 창 크기는 DIP 그대로 (화면 없는 창의 배율은 1.0이라 Width/Height 그대로 비교할 수 있다)
        Assert.Equal(400, saved.Width, 1.0);
        Assert.Equal(200, saved.Height, 1.0);
    }

    [AvaloniaFact]
    public async Task First_show_centers_on_the_primary_work_area_and_saves_it()
    {
        var c = Create();
        c.ScreensOverride = SmallScreen;
        c.Initialize();
        Assert.True(double.IsNaN(c.Layout.Left));

        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);

        var (w, h) = (c.Layout.Width, c.Layout.Height);
        Assert.Equal((1280 - w) / 2, c.Layout.Left, 6);
        Assert.Equal((680 - h) / 2, c.Layout.Top, 6);
        var saved = Reload().ImageWidget;
        Assert.Equal(c.Layout.Left, saved.Left, 6);
        Assert.Equal(c.Layout.Top, saved.Top, 6);
        Assert.Equal(new PixelPoint((int)Math.Round((1280 - w) / 2), (int)Math.Round((680 - h) / 2)), c.Window!.Position);
    }

    [AvaloniaFact]
    public async Task Saved_position_off_screen_is_clamped_back()
    {
        var path = _store.Import(_images.Png(100, 100, SKColors.Blue));
        var c = Create(l =>
        {
            l.ImagePath = path;
            l.Left = 100000;
            l.Top = -100000;
        });
        c.ScreensOverride = SmallScreen;

        c.Initialize();
        await Loaded(c);

        // 오른쪽은 48 px 남기고, 위는 가장자리까지
        Assert.Equal(new PixelPoint(1280 - 48, 0), c.Window!.Position);
    }

    [AvaloniaFact]
    public void Missing_image_file_is_cleared_on_initialize()
    {
        var c = Create(l =>
        {
            l.ImagePath = Path.Combine(_dir, "gone.png");
            l.ImageName = "gone.png";
        });

        c.Initialize();

        Assert.Null(c.Layout.ImagePath);
        Assert.Null(Reload().ImageWidget.ImagePath);
        Assert.False(c.Window!.IsVisible);
    }

    [AvaloniaFact]
    public async Task Desktop_restart_recreates_the_window_and_reloads_the_image()
    {
        var c = Create();
        c.Initialize();
        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);
        var old = c.Window!;

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();
        await Loaded(c);

        var current = c.Window;
        Assert.NotNull(current);
        Assert.NotSame(old, current);
        Assert.True(current.IsVisible);
        Assert.Equal(2.0, current.AspectRatio, 6);
        Assert.Single(_platform.Forgotten);
    }

    [AvaloniaFact]
    public async Task Unexpected_close_recreates_the_window_later()
    {
        var c = Create();
        c.RecreateDelay = TimeSpan.FromMilliseconds(20);
        c.Initialize();
        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);
        var old = c.Window!;

        old.Close();
        Assert.Null(c.Window);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (c.Window is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
        await Loaded(c);

        Assert.NotNull(c.Window);
        Assert.NotSame(old, c.Window);
        Assert.True(c.Window.IsVisible);
        Assert.Equal(2.0, c.Window.AspectRatio, 6);
    }

    [AvaloniaFact]
    public async Task Dispose_closes_the_window_and_unsubscribes()
    {
        var c = Create();
        c.Initialize();
        Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
        await Loaded(c);
        var window = c.Window!;
        var closed = false;
        window.Closed += (_, _) => closed = true;

        c.Dispose();

        Assert.True(closed);
        Assert.Null(c.Window);
        Assert.Equal(0, window.AspectRatio); // 이미지도 해제
        Assert.Equal(0, _platform.DesktopRestartedSubscribers);
        Assert.Equal(0, _platform.SessionLockSubscribers);

        _platform.RaiseDesktopRestarted();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(c.Window);
    }
}
