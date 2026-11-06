using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>창이 없는 상태 컨트롤러. 설정은 임시 폴더에 저장하고 끝나면 지운다.</summary>
public sealed class WidgetControllerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-ctl-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;
    private readonly ImageStore _images;

    public WidgetControllerTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
        _images = new ImageStore(Path.Combine(_dir, "images"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private InfoWidgetController Info() => new(_settings, NullLogger<InfoWidgetController>.Instance);
    private ImageWidgetController Image() => new(_settings, _images, TestLoaders.Create(), NullLogger<ImageWidgetController>.Instance);
    private FileWidgetController Files() => new(_settings, NullLogger<FileWidgetController>.Instance);
    private MediaWidgetController Media() => new(_settings, NullLogger<MediaWidgetController>.Instance);

    /// <summary>디스크에서 설정을 다시 읽어, 정말 저장됐는지 확인한다.</summary>
    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    [Fact]
    public void Info_Update_saves_and_raises_LayoutChanged()
    {
        var c = Info();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        c.Update(l => l.Opacity = 0.5);

        Assert.Equal(1, raised);
        Assert.Equal(0.5, c.Layout.Opacity);
        Assert.Equal(0.5, Reload().Widget.Opacity);
    }

    [Fact]
    public void Image_Update_saves_and_raises_LayoutChanged()
    {
        var c = Image();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        c.Update(l => l.Opacity = 0.5);

        Assert.Equal(1, raised);
        Assert.Equal(0.5, Reload().ImageWidget.Opacity);
    }

    [Fact]
    public void File_Update_saves_and_raises_LayoutChanged()
    {
        var c = Files();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        c.Update(l => l.Opacity = 0.5);

        Assert.Equal(1, raised);
        Assert.Equal(0.5, Reload().FileWidget.Opacity);
    }

    [Fact]
    public void Media_Update_saves_and_raises_LayoutChanged()
    {
        var c = Media();
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        c.Update(l => l.Opacity = 0.5);

        Assert.Equal(1, raised);
        Assert.Equal(0.5, Reload().MediaWidget.Opacity);
    }

    [Fact]
    public void ApplyLayout_upgrades_legacy_widget_size()
    {
        var c = Info();
        var legacy = new WidgetLayout { Width = 550 /* 예전 기본 너비 */ };

        c.ApplyLayout(legacy);

        Assert.Equal(WidgetLayout.DefaultWidth, c.Layout.Width);
        Assert.Equal(WidgetLayout.DefaultWidth, Reload().Widget.Width);
    }

    [Fact]
    public void GetCurrentLayout_returns_a_copy()
    {
        var info = Info();
        var infoCopy = info.GetCurrentLayout();
        infoCopy.Opacity = 0.123;
        Assert.NotEqual(0.123, info.Layout.Opacity);

        var image = Image();
        var imageCopy = image.GetCurrentLayout();
        imageCopy.Opacity = 0.123;
        Assert.NotEqual(0.123, image.Layout.Opacity);

        var file = Files();
        var fileCopy = file.GetCurrentLayout();
        fileCopy.Opacity = 0.123;
        Assert.NotEqual(0.123, file.Layout.Opacity);

        var media = Media();
        var mediaCopy = media.GetCurrentLayout();
        mediaCopy.Opacity = 0.123;
        Assert.NotEqual(0.123, media.Layout.Opacity);
    }

    [Fact]
    public void SetEditMode_raises_LayoutChanged_without_saving()
    {
        // 설정 파일이 아직 없는 상태에서 편집 모드를 켜도 파일이 생기지 않아야 한다
        var path = _settingsPath;
        var existed = File.Exists(path);
        var before = existed ? File.GetLastWriteTimeUtc(path) : default;
        var info = Info();
        var raised = 0;
        info.LayoutChanged += (_, _) => raised++;

        info.SetEditMode(true);
        Image().SetEditMode(true);
        Files().SetEditMode(true);
        Media().SetEditMode(true);

        Assert.True(info.IsEditMode);
        Assert.Equal(1, raised);
        Assert.Equal(existed, File.Exists(path));
        Assert.Equal(before, File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default);
    }

    /// <summary>가로 40 x 세로 20 PNG를 만든다.</summary>
    private string MakePng(string name)
    {
        var path = Path.Combine(_dir, name);
        using var bitmap = new WriteableBitmap(new PixelSize(40, 20), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var file = File.Create(path))
            bitmap.Save(file, new PngBitmapEncoderOptions());
        return path;
    }

    [AvaloniaFact]
    public void SetImage_copies_into_the_store_and_RemoveImage_clears()
    {
        var c = Image();
        var source = MakePng("pic.png");

        Assert.True(c.SetImage(source));

        var stored = c.Layout.ImagePath!;
        Assert.True(_images.Contains(stored));
        Assert.True(File.Exists(stored));
        Assert.Equal("pic.png", c.Layout.ImageName);
        Assert.True(c.Layout.Visible);
        Assert.Null(c.Error);
        Assert.Equal(2.0, c.Layout.Width / c.Layout.Height, 3); // 이미지 비율대로

        c.RemoveImage();

        Assert.Null(c.Layout.ImagePath);
        Assert.Null(c.Layout.ImageName);
        Assert.Null(Reload().ImageWidget.ImagePath);
    }

    [AvaloniaFact]
    public void SetImage_reports_an_error_for_a_file_that_is_not_an_image()
    {
        var c = Image();
        var fake = Path.Combine(_dir, "notes.png");
        File.WriteAllText(fake, "not an image");
        var raised = 0;
        c.LayoutChanged += (_, _) => raised++;

        Assert.False(c.SetImage(fake));

        Assert.NotNull(c.Error);
        Assert.Null(c.Layout.ImagePath);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void SetWidth_keeps_the_aspect_ratio()
    {
        var c = Image();
        c.Update(l =>
        {
            l.Width = 300;
            l.Height = 150;
        });

        c.SetWidth(600);

        Assert.Equal(600, c.Layout.Width);
        Assert.Equal(300, c.Layout.Height, 6);

        c.SetWidth(1); // 최소 크기 아래로는 안 줄어든다
        Assert.Equal(ImageWidgetLayout.MinSize, c.Layout.Width);
    }

    [Fact]
    public void AddFolders_skips_duplicates()
    {
        var c = Files();
        var a = Path.Combine(_dir, "a");
        var b = Path.Combine(_dir, "b");

        c.AddFolders([a, b]);
        c.AddFolders([a, a + Path.DirectorySeparatorChar]);

        Assert.Equal(2, c.Layout.Folders.Count);
        Assert.True(c.Layout.Visible);
        Assert.Equal(c.Layout.Folders[0], c.Layout.CurrentFolder);
        Assert.True(c.ContainsFolder(b));
    }

    [Fact]
    public void RemoveFolder_ignores_case_like_the_wpf_app()
    {
        var c = Files();
        var a = Path.Combine(_dir, "Docs");
        c.AddFolders([a]);

        c.RemoveFolder(a.ToUpperInvariant());

        Assert.False(c.ContainsFolder(a));
        Assert.Empty(c.Layout.Folders);
    }
}
