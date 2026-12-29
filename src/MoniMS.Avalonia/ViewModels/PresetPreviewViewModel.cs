using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using MoniMS.Avalonia.Imaging;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.ViewModels;

/// <summary>
/// 선택한 프리셋의 미리보기 (WPF PresetPreviewViewModel을 옮긴 것). 계산은 Core <see cref="PresetPreviewLayout"/>가 하고,
/// 여기서는 브러시와 그림으로 바꾼다. 캔버스 좌표 = 기준 화면의 실제 픽셀 (Viewbox가 화면 크기에 맞게 줄인다).
/// 배경화면·사진은 만든 직후에는 비어 있고 <see cref="LoadImagesAsync"/>가 백그라운드에서 읽어 채운다.
/// 선택이 바뀌면 설정 창이 새 미리보기를 만들므로, 늦게 끝난 옛 미리보기의 그림은 지금 미리보기에 닿지 않는다.
/// 그림을 읽지 못하면(깨졌거나 너무 큼) WPF처럼 없는 파일과 같게 보인다: 사진 칸을 지우고 줄에 "image missing".
/// </summary>
public sealed partial class PresetPreviewViewModel : ObservableObject
{
    private const int WallpaperThumbnailSide = 640;
    private const int PictureThumbnailSide = 480;

    private PresetPreviewLayout _layout; // 그림을 읽지 못하면 바뀐다 (UI 스레드에서만)
    private readonly ImageLoader _loader;
    private Task? _loading;

    public PresetPreviewViewModel(PresetPreviewLayout layout, ImageLoader loader)
    {
        _layout = layout;
        _loader = loader;
        WallpaperStretch = layout.WallpaperStretch switch
        {
            PreviewStretch.Uniform => Stretch.Uniform,
            PreviewStretch.Fill => Stretch.Fill,
            PreviewStretch.None => Stretch.None,
            _ => Stretch.UniformToFill,
        };
        DesktopBackground = Solid(layout.Background, 1);
        WidgetBrush = Box(layout.Widget);
        FilesBrush = Box(layout.Files);
        MediaBrush = Box(layout.Media);
        AccentSwatch = layout.Accent is { } accent ? Solid(accent, 1) : null;
    }

    public string Name => _layout.Name;
    public double CanvasWidth => _layout.CanvasWidth;
    public double CanvasHeight => _layout.CanvasHeight;

    /// <summary>배경화면 축소본 (읽기 전이거나 파일이 없거나 깨졌으면 null → 바탕 색만 보인다).</summary>
    [ObservableProperty] private Bitmap? _wallpaperImage;

    public Stretch WallpaperStretch { get; }
    public IBrush DesktopBackground { get; }
    public IReadOnlyList<PreviewIcon> Icons => _layout.Icons;

    // ----- 정보 위젯 -----
    public bool HasWidget => _layout.Widget is not null;
    public double WidgetLeft => _layout.Widget?.Rect.Left ?? 0;
    public double WidgetTop => _layout.Widget?.Rect.Top ?? 0;
    public double WidgetWidth => _layout.Widget?.Rect.Width ?? 0;
    public double WidgetHeight => _layout.Widget?.Rect.Height ?? 0;
    public IBrush WidgetBrush { get; }

    // ----- 사진 위젯: 그림이 오기 전에도 자리는 그린다 (읽지 못하면 지운다) -----
    public bool HasImage => _layout.Image is not null;
    public double ImageLeft => _layout.Image?.Rect.Left ?? 0;
    public double ImageTop => _layout.Image?.Rect.Top ?? 0;
    public double ImageWidth => _layout.Image?.Rect.Width ?? 0;
    public double ImageHeight => _layout.Image?.Rect.Height ?? 0;
    public CornerRadius ImageCornerRadius => new(_layout.Image?.CornerRadius ?? 0);
    public double ImageOpacity => _layout.Image?.Opacity ?? 1;

    /// <summary>사진 축소본 (읽기 전이거나 깨졌으면 null).</summary>
    [ObservableProperty] private Bitmap? _imagePicture;

    // ----- 파일 위젯 -----
    public bool HasFiles => _layout.Files is not null;
    public double FilesLeft => _layout.Files?.Rect.Left ?? 0;
    public double FilesTop => _layout.Files?.Rect.Top ?? 0;
    public double FilesWidth => _layout.Files?.Rect.Width ?? 0;
    public double FilesHeight => _layout.Files?.Rect.Height ?? 0;
    public IBrush FilesBrush { get; }

    // ----- 음악 위젯 -----
    public bool HasMedia => _layout.Media is not null;
    public double MediaLeft => _layout.Media?.Rect.Left ?? 0;
    public double MediaTop => _layout.Media?.Rect.Top ?? 0;
    public double MediaWidth => _layout.Media?.Rect.Width ?? 0;
    public double MediaHeight => _layout.Media?.Rect.Height ?? 0;
    public IBrush MediaBrush { get; }

    // ----- 강조색 + 요약 -----
    /// <summary>강조색 칸 (자동 강조색이거나 테마를 저장하지 않았으면 null).</summary>
    public IBrush? AccentSwatch { get; }
    public string AccentText => _layout.AccentText;

    /// <summary>강조색 줄을 보일지. WPF처럼 테마를 저장하지 않았어도 라벨은 보이고, 이 OS가 테마를 못 바꿀 때만 숨긴다.</summary>
    public bool ShowAccent => _layout.ShowAccent;

    public IReadOnlyList<PreviewRow> Rows => _layout.Rows;

    /// <summary>
    /// 배경화면(640 px)과 사진(480 px)을 백그라운드에서 읽어 UI 스레드에서 채운다. 여러 번 불러도 한 번만 읽는다.
    /// 파일이 없거나 깨졌으면 그림 없이 두고 그 줄에 "image missing"을 붙인다 (ImageLoader가 경고 로그를 남기고 null을 돌려준다).
    /// </summary>
    public Task LoadImagesAsync() => _loading ??= LoadCoreAsync();

    private async Task LoadCoreAsync()
    {
        var wallpaperFile = _layout.WallpaperFile;
        var pictureFile = _layout.Image?.File;
        if (wallpaperFile is null && pictureFile is null)
            return;
        var (wallpaper, picture) = await Task.Run(() => (
            wallpaperFile is null ? null : _loader.LoadThumbnail(wallpaperFile, WallpaperThumbnailSide),
            pictureFile is null ? null : _loader.LoadThumbnail(pictureFile, PictureThumbnailSide)));
        if (Dispatcher.UIThread.CheckAccess())
            Apply();
        else
            await Dispatcher.UIThread.InvokeAsync(Apply);

        void Apply()
        {
            WallpaperImage = wallpaper;
            ImagePicture = picture;
            var missingWallpaper = wallpaperFile is not null && wallpaper is null;
            var missingPicture = pictureFile is not null && picture is null;
            if (!missingWallpaper && !missingPicture)
                return;
            _layout = _layout.WithMissingImages(missingWallpaper, missingPicture);
            OnPropertyChanged(nameof(Rows));
            if (missingPicture)
                OnPropertyChanged(nameof(HasImage));
        }
    }

    /// <summary>위젯 상자 색 (Core가 정한 알파, 최소 0.25 적용 후). 상자가 없으면 투명.</summary>
    private static IBrush Box(PreviewBox? box) => box is null ? Brushes.Transparent : Solid(box.Color, box.Alpha);

    private static ImmutableSolidColorBrush Solid(Rgb c, double alpha) =>
        new(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B));
}
