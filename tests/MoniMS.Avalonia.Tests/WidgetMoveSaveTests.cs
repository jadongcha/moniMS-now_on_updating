using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>
/// 편집 모드에서 옮긴 위치 저장 (정보·사진·음악·파일 위젯 공통).
/// OS가 창을 옮기는 것은 편집 모드에서 window.Position을 바꾸는 것으로 흉내 낸다.
/// (Windows에서 BeginMoveDrag는 끌기가 끝나기 전에 돌아오므로, 저장은 위치 변경에서 해야 한다.)
/// </summary>
public sealed class WidgetMoveSaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-move-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly CountingSettings _settings;
    private readonly TestImages _images = new();
    private readonly List<IDisposable> _controllers = [];

    public WidgetMoveSaveTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new CountingSettings(new SettingsStore(_settingsPath));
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

    /// <summary>1920×1080 @100% 주 화면 하나.</summary>
    private static IReadOnlyList<ScreenArea> Screen() =>
        [new ScreenArea(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1040), 1, true)];

    /// <summary>위젯 종류마다 다른 것을 한데 모은 것.</summary>
    private sealed record Subject(
        Window Window,
        Action<bool> SetEditMode,
        Func<AppSettings, (double Left, double Top)> PositionOf,
        Action<double, double> PlaceAt,
        IReadOnlyList<ScreenArea> Screens);

    /// <summary>위젯을 (100, 50) DIP에 띄운다.</summary>
    private async Task<Subject> Show(string kind)
    {
        switch (kind)
        {
            case "info":
            {
                var l = _settings.Current.Widget;
                (l.Left, l.Top) = (100, 50);
                var c = new InfoWidgetController(_settings, new InfoWidgetViewModel(new FakeSystemMonitor()), new FakeTheme(),
                    new FakeWidgetPlatform(), NullLogger<InfoWidgetController>.Instance);
                _controllers.Add(c);
                c.Initialize();
                var window = c.Window!;
                return new Subject(window, c.SetEditMode, s => (s.Widget.Left, s.Widget.Top),
                    (left, top) => c.Update(x => (x.Left, x.Top) = (left, top)), ScreenAreas.From(window.Screens));
            }
            case "image":
            {
                var c = new ImageWidgetController(_settings, new ImageStore(Path.Combine(_dir, "images")), TestLoaders.Create(),
                    new FakeTheme(), new FakeWidgetPlatform(), NullLogger<ImageWidgetController>.Instance)
                {
                    ScreensOverride = Screen,
                };
                _controllers.Add(c);
                c.Initialize();
                Assert.True(c.SetImage(_images.Png(200, 100, SKColors.Blue)));
                c.Update(x => (x.Left, x.Top) = (100, 50));
                if (c.PendingLoad is { } load)
                    await load;
                Dispatcher.UIThread.RunJobs();
                return new Subject(c.Window!, c.SetEditMode, s => (s.ImageWidget.Left, s.ImageWidget.Top),
                    (left, top) => c.Update(x => (x.Left, x.Top) = (left, top)), Screen());
            }
            case "media":
            {
                var l = _settings.Current.MediaWidget;
                l.Visible = true;
                (l.Left, l.Top) = (100, 50);
                var c = new MediaWidgetController(_settings, new FakeTheme(), new MediaWidgetViewModel(new FakeMedia(), new FakeVolume()),
                    new FakeWidgetPlatform(), new FakeCapabilities(), NullLogger<MediaWidgetController>.Instance)
                {
                    ScreensOverride = Screen,
                };
                _controllers.Add(c);
                c.Initialize();
                return new Subject(c.CurrentWindow!, c.SetEditMode, s => (s.MediaWidget.Left, s.MediaWidget.Top),
                    (left, top) => c.Update(x => (x.Left, x.Top) = (left, top)), Screen());
            }
            case "file":
            {
                var folder = Path.Combine(_dir, "files");
                Directory.CreateDirectory(folder);
                var l = _settings.Current.FileWidget;
                l.Visible = true;
                l.Folders = [folder];
                (l.Left, l.Top) = (100, 50);
                var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), new FakeFileShell(), NaturalNameComparer.Instance,
                    NullLogger<FileWidgetViewModel>.Instance);
                var c = new FileWidgetController(_settings, new FakeTheme(), vm, new FakeFileShell(), new FakeDialogs(),
                    new FakeCapabilities(), new FakeWidgetPlatform(), NullLogger<FileWidgetController>.Instance)
                {
                    ScreensOverride = Screen,
                };
                _controllers.Add(c);
                c.Initialize();
                if (vm.PendingLoad is { } load)
                    await load;
                Dispatcher.UIThread.RunJobs();
                return new Subject(c.CurrentWindow!, c.SetEditMode, s => (s.FileWidget.Left, s.FileWidget.Top),
                    (left, top) => c.Update(x => (x.Left, x.Top) = (left, top)), Screen());
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
        Assert.True(condition(), "timed out waiting for " + what);
    }

    [AvaloniaTheory]
    [InlineData("info")]
    [InlineData("image")]
    [InlineData("media")]
    [InlineData("file")]
    public async Task Leaving_edit_mode_right_after_a_move_keeps_the_dropped_position(string kind)
    {
        var s = await Show(kind);
        s.SetEditMode(true);

        // OS가 창을 놓은 곳 (스냅 반영 후)
        s.Window.Position = new PixelPoint(300, 200);
        s.SetEditMode(false);

        Assert.Equal(new PixelPoint(300, 200), s.Window.Position);
        var (left, top) = WidgetPlacement.ToDips(300, 200, s.Screens);
        Assert.Equal((left, top), s.PositionOf(_settings.Current));
        Assert.Equal((left, top), s.PositionOf(Reload()));
    }

    [AvaloniaTheory]
    [InlineData("info")]
    [InlineData("image")]
    [InlineData("media")]
    [InlineData("file")]
    public async Task One_drag_writes_settings_once_after_it_stops(string kind)
    {
        var s = await Show(kind);
        s.SetEditMode(true);
        var before = _settings.Saves;

        // 끄는 동안 위치가 여러 번 바뀐다
        s.Window.Position = new PixelPoint(200, 120);
        s.Window.Position = new PixelPoint(250, 160);
        s.Window.Position = new PixelPoint(300, 200);

        Assert.Equal(before, _settings.Saves); // 아직 쓰지 않았다
        var (left, top) = WidgetPlacement.ToDips(300, 200, s.Screens);
        Assert.Equal((left, top), s.PositionOf(_settings.Current)); // 메모리의 레이아웃은 바로 따라간다
        await WaitFor(() => _settings.Saves > before, "the delayed save");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before + 1, _settings.Saves);
        Assert.Equal((left, top), s.PositionOf(Reload()));

        // 편집 모드를 끌 때는 더 쓸 것이 없다
        s.SetEditMode(false);
        Assert.Equal(before + 1, _settings.Saves);
    }

    [AvaloniaTheory]
    [InlineData("info")]
    [InlineData("image")]
    [InlineData("media")]
    [InlineData("file")]
    public async Task Placing_the_window_does_not_change_the_saved_position(string kind)
    {
        var s = await Show(kind);
        s.SetEditMode(true);

        // 화면 밖 위치: 창은 화면 안으로 당겨 놓지만 저장된 값은 그대로 (모니터를 다시 꽂으면 돌아간다)
        s.PlaceAt(-5000, 50);
        s.SetEditMode(false);

        Assert.NotEqual(-5000, WidgetPlacement.ToDips(s.Window.Position.X, s.Window.Position.Y, s.Screens).Left);
        Assert.Equal((-5000, 50), s.PositionOf(_settings.Current));
        Assert.Equal((-5000, 50), s.PositionOf(Reload()));
    }

    [AvaloniaTheory]
    [InlineData("info")]
    [InlineData("image")]
    [InlineData("media")]
    [InlineData("file")]
    public async Task Moving_outside_edit_mode_is_not_saved(string kind)
    {
        var s = await Show(kind);

        s.Window.Position = new PixelPoint(300, 200);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((100, 50), s.PositionOf(_settings.Current));
    }

    [AvaloniaTheory]
    [InlineData("info")]
    [InlineData("image")]
    [InlineData("media")]
    [InlineData("file")]
    public async Task Dispose_saves_a_pending_move(string kind)
    {
        var s = await Show(kind);
        s.SetEditMode(true);

        s.Window.Position = new PixelPoint(300, 200);
        foreach (var c in _controllers)
            c.Dispose();

        var (left, top) = WidgetPlacement.ToDips(300, 200, s.Screens);
        Assert.Equal((left, top), s.PositionOf(Reload()));
    }
}
