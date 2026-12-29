using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>미리보기 view model: Core 레이아웃을 브러시·그림으로 바꾼다. 그림은 나중에 백그라운드에서 읽는다.</summary>
public sealed class PresetPreviewViewModelTests : IDisposable
{
    private readonly TestImages _images = new();

    public void Dispose() => _images.Dispose();

    private static readonly PreviewScreen NoScreen = new(0, 0, 0);

    private PresetPreviewLayout Layout(Preset preset) =>
        PresetPreviewLayout.Create(preset, _images.Directory, NoScreen, new FakeCapabilities());

    /// <summary>배경화면·사진이 있는 프리셋 (파일은 실제 PNG).</summary>
    private Preset WithPictures()
    {
        _images.Png(64, 32, SKColors.Red, "w.png");
        _images.Png(20, 10, SKColors.Blue, "p.png");
        return new Preset
        {
            Name = "Pictures",
            Wallpaper = new WallpaperSettings
            {
                BackgroundColor = "#112233",
                Monitors = [new MonitorWallpaper { Index = 0, Width = 1920, Height = 1080, ImageFile = "w.png" }],
            },
            ImageWidget = new ImageWidgetLayout
            {
                ImagePath = "p.png", ImageName = "p.png", Left = 10, Top = 20, Width = 300, Height = 200, CornerRadius = 12, Opacity = 0.5,
            },
        };
    }

    [AvaloniaFact]
    public async Task Shows_layout_before_images_load()
    {
        var vm = new PresetPreviewViewModel(Layout(WithPictures()), TestLoaders.Create());

        // 만든 직후: 자리는 그리지만 그림은 아직 없다
        Assert.Null(vm.WallpaperImage);
        Assert.Null(vm.ImagePicture);
        Assert.True(vm.HasImage);
        Assert.Equal("Pictures", vm.Name);
        Assert.Equal(1920, vm.CanvasWidth);
        Assert.Equal(1080, vm.CanvasHeight);
        Assert.Equal(Color.FromRgb(0x11, 0x22, 0x33), Assert.IsAssignableFrom<ISolidColorBrush>(vm.DesktopBackground).Color);
        Assert.Equal(new CornerRadius(12), vm.ImageCornerRadius);
        Assert.Equal(0.5, vm.ImageOpacity);
        Assert.Equal(10, vm.ImageLeft);
        Assert.Equal(20, vm.ImageTop);

        await vm.LoadImagesAsync();

        Assert.NotNull(vm.WallpaperImage);
        Assert.Equal(new PixelSize(64, 32), vm.WallpaperImage!.PixelSize);
        Assert.NotNull(vm.ImagePicture);
        Assert.Equal(new PixelSize(20, 10), vm.ImagePicture!.PixelSize);
    }

    [AvaloniaFact]
    public async Task Missing_files_leave_images_empty()
    {
        // 레이아웃을 만든 뒤 파일이 지워진 경우와 깨진 파일
        Localizer.Instance.Apply(AppLanguage.English);
        var layout = Layout(WithPictures());
        File.Delete(layout.WallpaperFile!);
        File.WriteAllBytes(layout.Image!.File, [1, 2, 3]);
        var vm = new PresetPreviewViewModel(layout, TestLoaders.Create());
        Assert.True(vm.HasImage); // 읽기 전에는 자리를 그린다
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.LoadImagesAsync();

        Assert.Null(vm.WallpaperImage);
        Assert.Null(vm.ImagePicture);
        // WPF처럼 읽지 못한 그림은 없는 파일과 같다: 사진 칸을 그리지 않고 줄에 "image missing"
        Assert.False(vm.HasImage);
        Assert.Equal("1 monitor(s) · Fill · image missing", vm.Rows.Single(r => r.Label == "Wallpaper").Value);
        Assert.Equal("p.png · 300×200 · image missing", vm.Rows.Single(r => r.Label == "Image").Value);
        Assert.Contains(nameof(vm.Rows), changed);
        Assert.Contains(nameof(vm.HasImage), changed);
    }

    [AvaloniaFact]
    public async Task Layout_without_pictures_loads_nothing()
    {
        var vm = new PresetPreviewViewModel(Layout(new Preset { Name = "Empty" }), TestLoaders.Create());

        await vm.LoadImagesAsync();

        Assert.Null(vm.WallpaperImage);
        Assert.False(vm.HasImage);
        Assert.False(vm.HasWidget);
        Assert.False(vm.HasFiles);
        Assert.False(vm.HasMedia);
        Assert.Null(vm.AccentSwatch);
        // WPF처럼 테마를 저장하지 않았어도 강조색 줄(라벨)은 보이고 칸·글자만 비어 있다
        Assert.True(vm.ShowAccent);
        Assert.Equal("", vm.AccentText);
    }

    [AvaloniaFact]
    public void Accent_row_is_hidden_when_the_os_cannot_change_theme_colors()
    {
        var preset = new Preset { Name = "Theme", Theme = new ThemeSettings { AccentColor = "#ff8800" } };
        var layout = PresetPreviewLayout.Create(preset, _images.Directory, NoScreen, new FakeCapabilities { SupportsThemeColors = false });
        var vm = new PresetPreviewViewModel(layout, TestLoaders.Create());

        Assert.False(vm.ShowAccent);
        Assert.Null(vm.AccentSwatch);
    }

    [AvaloniaFact]
    public void Widget_boxes_and_accent_become_brushes()
    {
        var preset = new Preset
        {
            Name = "Boxes",
            Theme = new ThemeSettings { AccentColor = "#ff8800" },
            Widget = new WidgetLayout { Style = WidgetStyle.Glass, Opacity = 0.5 },
            FileWidget = new FileWidgetLayout { Folders = ["C:\\x"], Left = 1, Top = 2, Width = 300, Height = 400 },
            MediaWidget = new MediaWidgetLayout { Visible = true, Style = WidgetStyle.Light, Left = 5, Top = 6, Width = 360, Height = 160 },
        };
        var layout = Layout(preset);
        var vm = new PresetPreviewViewModel(layout, TestLoaders.Create());

        Assert.True(vm.HasWidget);
        Assert.Equal(layout.Widget!.Rect.Left, vm.WidgetLeft);
        Assert.Equal(layout.Widget.Rect.Width, vm.WidgetWidth);
        // 유리 0.4 × 불투명도 0.5 = 0.2 → 최소 0.25
        Assert.Equal(Color.FromArgb((byte)(0.25 * 255), 0, 0, 0), ColorOf(vm.WidgetBrush));
        Assert.True(vm.HasFiles);
        Assert.Equal(1, vm.FilesLeft);
        Assert.Equal(400, vm.FilesHeight);
        Assert.Equal(Color.FromArgb((byte)(0.92 * 255), 0x1F, 0x20, 0x23), ColorOf(vm.FilesBrush));
        Assert.True(vm.HasMedia);
        Assert.Equal(6, vm.MediaTop);
        Assert.Equal(Color.FromArgb((byte)(0.92 * 255), 0xF9, 0xFA, 0xFB), ColorOf(vm.MediaBrush));
        Assert.Equal(Color.FromRgb(0xFF, 0x88, 0x00), ColorOf(vm.AccentSwatch));
        Assert.Equal("#FF8800", vm.AccentText);
        Assert.True(vm.ShowAccent);
        Assert.Same(layout.Rows, vm.Rows);
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
}
