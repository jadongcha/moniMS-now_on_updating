using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;

namespace MoniMS.Core.Tests;

[Collection(LocalizerInstanceDefinition.Name)] // 한국어 시험이 Localizer.Instance를 바꾼다
public sealed class PresetPreviewLayoutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moni-preview-" + Guid.NewGuid().ToString("N"));
    private static readonly PreviewScreen Screen1080 = new(1920, 1080, 1);

    public PresetPreviewLayoutTests()
    {
        Directory.CreateDirectory(_dir);
        Localizer.Instance.Apply(AppLanguage.English);
    }

    public void Dispose()
    {
        Localizer.Instance.Apply(AppLanguage.English);
        Directory.Delete(_dir, recursive: true);
    }

    private sealed class Caps(bool all) : IPlatformCapabilities
    {
        public bool SupportsDesktopIcons => all;
        public bool SupportsPerAppVolume => all;
        public bool SupportsWallpaper => all;
        public bool SupportsThemeColors => all;
        public bool SupportsMediaSessions => all;
        public bool SupportsStartupRegistration => all;
        public bool SupportsFileActions => all;
    }

    private static readonly IPlatformCapabilities Windows = new Caps(true);
    private static readonly IPlatformCapabilities Linux = new Caps(false);

    private static Preset Empty() => new() { Name = "P", UpdatedAt = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero) };

    private PresetPreviewLayout Create(Preset p, PreviewScreen? screen = null, IPlatformCapabilities? caps = null) =>
        PresetPreviewLayout.Create(p, _dir, screen ?? Screen1080, caps ?? Windows);

    private static string Row(PresetPreviewLayout l, string label) => l.Rows.Single(r => r.Label == label).Value;

    private static MonitorWallpaper Monitor(int w, int h, int index = 0, int left = 0, string? file = null) =>
        new() { Index = index, Left = left, Width = w, Height = h, ImageFile = file };

    [Fact]
    public void Canvas_uses_icon_resolution_first()
    {
        var p = Empty();
        p.Icons = new DesktopIconLayout { ScreenWidth = 3840, ScreenHeight = 2160 };
        p.Wallpaper = new WallpaperSettings { Monitors = [Monitor(1920, 1080)] };
        var l = Create(p, new PreviewScreen(2560, 1440, 1));
        Assert.Equal(3840, l.CanvasWidth);
        Assert.Equal(2160, l.CanvasHeight);
    }

    [Fact]
    public void Canvas_falls_back_to_the_primary_wallpaper_monitor()
    {
        var p = Empty();
        p.Wallpaper = new WallpaperSettings { Monitors = [Monitor(1280, 720, index: 0, left: 3000), Monitor(2560, 1440, index: 1)] };
        var l = Create(p, new PreviewScreen(1000, 1000, 1));
        Assert.Equal(2560, l.CanvasWidth); // (0,0)에 있는 모니터가 주 모니터
        Assert.Equal(1440, l.CanvasHeight);
    }

    [Fact]
    public void Canvas_falls_back_to_the_current_screen()
    {
        var l = Create(Empty(), new PreviewScreen(2560, 1440, 1.5));
        Assert.Equal(2560, l.CanvasWidth);
        Assert.Equal(1440, l.CanvasHeight);
    }

    [Fact]
    public void Unknown_screen_uses_1920x1080()
    {
        var p = Empty();
        p.FileWidget = new FileWidgetLayout { Folders = ["/a"], Left = 10, Top = 10 };
        var l = Create(p, new PreviewScreen(0, 0, 0));
        Assert.Equal(1920, l.CanvasWidth);
        Assert.Equal(1080, l.CanvasHeight);
        Assert.Equal(10, l.Files!.Rect.Left); // 배율 1로 계산
    }

    [Fact]
    public void Widget_positions_scale_from_dip_to_pixels()
    {
        var p = Empty();
        p.FileWidget = new FileWidgetLayout { Folders = ["/a"], Left = 100, Top = 40, Width = 400, Height = 200 };
        var l = Create(p, new PreviewScreen(2880, 1800, 1.75));
        Assert.Equal(2880, l.CanvasWidth);
        Assert.Equal(175, l.Files!.Rect.Left, 6);
        Assert.Equal(70, l.Files.Rect.Top, 6);
        Assert.Equal(700, l.Files.Rect.Width, 6);
        Assert.Equal(350, l.Files.Rect.Height, 6);
    }

    [Fact]
    public void NaN_positions_use_the_wpf_defaults()
    {
        var p = Empty();
        p.Widget = new WidgetLayout();
        p.ImageWidget = new ImageWidgetLayout { ImagePath = "a.png", ImageName = "a.png", Width = 300, Height = 200 };
        File.WriteAllBytes(Path.Combine(_dir, "a.png"), [1]);
        p.FileWidget = new FileWidgetLayout { Folders = ["/a"], Width = 400, Height = 200 };
        p.MediaWidget = new MediaWidgetLayout { Visible = true, Width = 360, Height = 160 };
        var l = Create(p); // 1920x1080, 배율 1

        var w = l.Widget!.Rect;
        Assert.Equal(1920 - w.Width - 24, w.Left, 6);
        Assert.Equal(24, w.Top, 6);

        Assert.Equal(810, l.Image!.Rect.Left, 6); // (1920-300)/2
        Assert.Equal(440, l.Image.Rect.Top, 6); // (1080-200)/2

        Assert.Equal((1920 - 400) * 0.3, l.Files!.Rect.Left, 6);
        Assert.Equal((1080 - 200) * 0.3, l.Files.Rect.Top, 6);

        Assert.Equal(1920 - 360 - 24, l.Media!.Rect.Left, 6);
        Assert.Equal(1080 - 48 - 160 - 24, l.Media.Rect.Top, 6);
    }

    [Fact]
    public void Info_widget_size_uses_legacy_upgrade_and_fit()
    {
        var p = Empty();
        // 예전 기본 크기(550x650) → 478x695로 올린 뒤 기준 화면(2880x1800, 200%) 비율로 맞춘다
        p.Widget = new WidgetLayout { Width = 550, Height = 650, Left = 0, Top = 0 };
        var l = Create(p, new PreviewScreen(1920, 1080, 1.25));
        // 가로 478*2/2880*1920/1.25 DIP, 세로 695*2/1800*1080/1.25 DIP → 픽셀 비율 1.25를 곱하면
        Assert.Equal(478.0 * 2 * 1920 / 2880, l.Widget!.Rect.Width, 6); // 637.3333
        Assert.Equal(834.0, l.Widget.Rect.Height, 6);
        Assert.Equal(637.333333, l.Widget.Rect.Width, 5);
    }

    [Fact]
    public void Colors_follow_style_with_minimum_alpha()
    {
        var p = Empty();
        p.Widget = new WidgetLayout { Style = WidgetStyle.Dark, Opacity = 0.8 };
        p.FileWidget = new FileWidgetLayout { Folders = ["/a"], Style = WidgetStyle.Light, Opacity = 1 };
        p.MediaWidget = new MediaWidgetLayout { Visible = true, Style = WidgetStyle.Glass, Opacity = 0.5 };
        var l = Create(p);
        Assert.Equal(Rgb.Parse("#141820"), l.Widget!.Color);
        Assert.Equal(0.8, l.Widget.Alpha, 6);
        Assert.Equal(Rgb.Parse("#F9FAFB"), l.Files!.Color);
        Assert.Equal(1.0, l.Files.Alpha, 6);
        Assert.Equal(Rgb.Parse("#000000"), l.Media!.Color);
        Assert.Equal(0.25, l.Media.Alpha, 6); // 0.4*0.5=0.2 → 최소 0.25

        p.Widget.Style = WidgetStyle.Light;
        Assert.Equal(Rgb.Parse("#F8FAFC"), Create(p).Widget!.Color);
    }

    [Fact]
    public void Missing_picture_file_reports_image_missing()
    {
        var p = Empty();
        p.ImageWidget = new ImageWidgetLayout
        {
            ImagePath = "gone.png", ImageName = "gone.png", Left = double.NaN, Top = double.NaN, Width = 300, Height = 200,
        };
        var l = Create(p);
        Assert.Null(l.Image);
        Assert.EndsWith(" · image missing", Row(l, "Image"));
        Assert.Equal("gone.png · 300×200 · image missing", Row(l, "Image"));
    }

    [Fact]
    public void Unreadable_images_are_marked_missing_like_missing_files()
    {
        // 파일은 있지만 읽지 못했을 때(깨졌거나 너무 큼): WPF처럼 그림을 빼고 줄에 "image missing"을 붙인다
        File.WriteAllBytes(Path.Combine(_dir, "w.png"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "a.png"), [1]);
        var p = Empty();
        p.Wallpaper = new WallpaperSettings { Position = WallpaperPosition.Fit, Monitors = [Monitor(1920, 1080, file: "w.png")] };
        p.ImageWidget = new ImageWidgetLayout { ImagePath = "a.png", ImageName = "a.png", Left = 10, Top = 20, Width = 100, Height = 50 };
        var l = Create(p);
        Assert.Equal("1 monitor(s) · Fit", Row(l, "Wallpaper"));
        Assert.Equal("a.png · 100×50", Row(l, "Image"));

        var picture = l.WithMissingImages(wallpaper: false, picture: true);
        Assert.Null(picture.Image);
        Assert.Equal(l.WallpaperFile, picture.WallpaperFile);
        Assert.Equal("a.png · 100×50 · image missing", Row(picture, "Image"));
        Assert.Equal("1 monitor(s) · Fit", Row(picture, "Wallpaper"));
        Assert.Equal("a.png · 100×50", Row(l, "Image")); // 원본은 그대로

        var both = picture.WithMissingImages(wallpaper: true, picture: true);
        Assert.Null(both.WallpaperFile);
        Assert.Equal("1 monitor(s) · Fit · image missing", Row(both, "Wallpaper"));
        Assert.Equal("a.png · 100×50 · image missing", Row(both, "Image")); // 두 번 붙지 않는다
        Assert.Equal(l.Rows.Count, both.Rows.Count);
    }

    [Fact]
    public void Existing_picture_file_is_drawn_with_its_full_path()
    {
        File.WriteAllBytes(Path.Combine(_dir, "a.png"), [1]);
        var p = Empty();
        p.ImageWidget = new ImageWidgetLayout
        {
            ImagePath = Path.Combine("elsewhere", "a.png"), ImageName = "a.png", Left = 10, Top = 20, Width = 100, Height = 50,
            CornerRadius = 8, Opacity = 0.5,
        };
        var l = Create(p);
        Assert.Equal(Path.Combine(_dir, "a.png"), l.Image!.File);
        Assert.Equal(8, l.Image.CornerRadius);
        Assert.Equal(0.5, l.Image.Opacity);
        Assert.Equal("a.png · 100×50", Row(l, "Image"));
    }

    [Fact]
    public void Hidden_widgets_are_not_drawn_but_listed()
    {
        var p = Empty();
        p.FileWidget = new FileWidgetLayout { Folders = [Path.Combine("x", "names")], Visible = false };
        var l = Create(p);
        Assert.Null(l.Files);
        Assert.Equal("names · hidden", Row(l, "Files"));
    }

    [Fact]
    public void Unsaved_parts_say_not_saved()
    {
        var l = Create(Empty());
        foreach (var label in new[] { "Wallpaper", "Theme", "Icons", "Widget", "Image", "Files", "Media" })
            Assert.Equal("not saved", Row(l, label));
        Assert.Equal("2026-03-04 05:06", Row(l, "Saved"));
        Assert.Null(l.Accent);
        // WPF처럼 테마를 저장하지 않았어도 강조색 줄(라벨)은 보인다
        Assert.True(l.ShowAccent);
        Assert.Equal("", l.AccentText);
    }

    [Fact]
    public void Unsupported_parts_are_hidden()
    {
        var p = Empty();
        File.WriteAllBytes(Path.Combine(_dir, "w.png"), [1]);
        p.Wallpaper = new WallpaperSettings { BackgroundColor = "#112233", Monitors = [Monitor(1920, 1080, file: "w.png")] };
        p.Theme = new ThemeSettings();
        p.Icons = new DesktopIconLayout { ScreenWidth = 1920, ScreenHeight = 1080, Icons = [new IconPosition { Name = "a", X = 1, Y = 2 }] };
        p.MediaWidget = new MediaWidgetLayout { Visible = true };
        var l = Create(p, caps: Linux);
        var labels = l.Rows.Select(r => r.Label).ToList();
        Assert.DoesNotContain("Wallpaper", labels);
        Assert.DoesNotContain("Theme", labels);
        Assert.DoesNotContain("Icons", labels);
        Assert.DoesNotContain("Media", labels);
        Assert.Contains("Saved", labels);
        Assert.Empty(l.Icons);
        Assert.Null(l.Media);
        Assert.Null(l.WallpaperFile);
        Assert.Equal(Rgb.Parse("#000000"), l.Background);
        Assert.Null(l.Accent);
        Assert.False(l.ShowAccent); // 테마를 못 바꾸는 OS에서는 강조색 줄도 숨긴다
    }

    [Fact]
    public void Supported_wallpaper_theme_icons_rows()
    {
        File.WriteAllBytes(Path.Combine(_dir, "w.png"), [1]);
        var p = Empty();
        p.Wallpaper = new WallpaperSettings
        {
            Position = WallpaperPosition.Fit, BackgroundColor = "#112233", Monitors = [Monitor(1920, 1080, file: "w.png")],
        };
        p.Theme = new ThemeSettings { AppsUseLightTheme = true, SystemUsesLightTheme = false, EnableTransparency = true, AccentColor = "#abcdef" };
        p.Icons = new DesktopIconLayout { Icons = [new IconPosition { Name = "a", X = 1, Y = 2 }] };
        var l = Create(p);
        Assert.Equal("1 monitor(s) · Fit", Row(l, "Wallpaper"));
        Assert.Equal(Path.Combine(_dir, "w.png"), l.WallpaperFile);
        Assert.Equal(PreviewStretch.Uniform, l.WallpaperStretch);
        Assert.Equal(Rgb.Parse("#112233"), l.Background);
        Assert.Equal("apps light · system dark · transparency", Row(l, "Theme"));
        Assert.Equal(Rgb.Parse("#ABCDEF"), l.Accent);
        Assert.Equal("#ABCDEF", l.AccentText);
        Assert.Equal("1 positions", Row(l, "Icons"));
        Assert.Equal(new PreviewIcon(1, 2, "a"), Assert.Single(l.Icons));

        p.Theme.AutoAccentFromWallpaper = true;
        l = Create(p);
        Assert.Null(l.Accent);
        Assert.Equal("auto (from wallpaper)", l.AccentText);

        File.Delete(Path.Combine(_dir, "w.png"));
        l = Create(p);
        Assert.Null(l.WallpaperFile);
        Assert.Equal("1 monitor(s) · Fit · image missing", Row(l, "Wallpaper"));
    }

    [Fact]
    public void Info_widget_and_media_rows()
    {
        var p = Empty();
        p.Widget = new WidgetLayout { Width = 400, Height = 600, Opacity = 0.5, FontFamily = " ", Sections = [WidgetSection.Cpu, WidgetSection.Gpu] };
        p.MediaWidget = new MediaWidgetLayout { Visible = true, Width = 360, Height = 160, VolumeTarget = MediaVolumeTarget.System };
        var l = Create(p);
        Assert.Equal("Dark · 400×600 · bg 50 % · JetBrains Mono", Row(l, "Widget"));
        Assert.Equal("CPU usage, GPU usage", Row(l, "Sections"));
        Assert.Equal("Dark · 360×160 · Windows volume", Row(l, "Media"));
    }

    [Fact]
    public void Rows_are_translated()
    {
        var p = Empty();
        p.Wallpaper = new WallpaperSettings { Position = WallpaperPosition.Tile, Monitors = [Monitor(1920, 1080)] };
        Localizer.Instance.Apply(AppLanguage.Korean);
        var l = Create(p);
        Assert.Equal("모니터 1개 · 바둑판식", Row(l, "배경화면"));
        Assert.Equal("저장 안 함", Row(l, "테마"));
    }

    [Theory]
    [InlineData(WallpaperPosition.Fit, PreviewStretch.Uniform)]
    [InlineData(WallpaperPosition.Stretch, PreviewStretch.Fill)]
    [InlineData(WallpaperPosition.Center, PreviewStretch.None)]
    [InlineData(WallpaperPosition.Tile, PreviewStretch.None)]
    [InlineData(WallpaperPosition.Fill, PreviewStretch.UniformToFill)]
    [InlineData(WallpaperPosition.Span, PreviewStretch.UniformToFill)]
    public void Wallpaper_stretch_maps_like_wpf(WallpaperPosition position, PreviewStretch expected)
    {
        var p = Empty();
        p.Wallpaper = new WallpaperSettings { Position = position, Monitors = [Monitor(1920, 1080)] };
        Assert.Equal(expected, Create(p).WallpaperStretch);
    }
}
