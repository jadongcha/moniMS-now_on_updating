using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 사진/GIF 위젯의 레이아웃 상태. 현재 레이아웃의 원본은 AppSettings.ImageWidget이고,
/// 이미지 파일은 ImageStore(앱 데이터 폴더의 images)에 복사해 둔 것을 쓴다.
/// 이번 세션에는 창이 없어서 저장과 알림만 한다 (창은 세션 2에서 생긴다).
/// </summary>
public sealed class ImageWidgetController(ISettingsStore settings, ImageStore store, ILogger<ImageWidgetController> logger) : IImageWidgetHost
{
    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public ImageWidgetLayout Layout => settings.Current.ImageWidget;

    public bool IsEditMode { get; private set; }

    /// <summary>마지막으로 이미지를 열지 못한 이유 (설정 창 표시용). 정상이면 null.</summary>
    public string? Error { get; private set; }

    /// <summary>
    /// 사진 크기를 맞출 때 쓰는 화면 작업 영역(너비, 높이). 창이 생기면(세션 2) 실제 화면 크기로 바꿔 끼운다.
    /// </summary>
    public Func<(double Width, double Height)> WorkArea { get; set; } = () => (1920, 1080);

    public ImageWidgetLayout GetCurrentLayout() => Layout.Clone();

    /// <summary>프리셋 적용: 이미지(프리셋 폴더 안의 파일)는 보관함으로 복사해서 쓴다 (프리셋을 지워도 남도록).</summary>
    public void ApplyLayout(ImageWidgetLayout layout)
    {
        var copy = layout.Clone();
        if (copy.ImagePath is { } path)
            copy.ImagePath = File.Exists(path) ? store.Import(path) : null;
        Commit(copy);
    }

    /// <summary>현재 레이아웃 일부만 바꿀 때.</summary>
    public void Update(Action<ImageWidgetLayout> change)
    {
        var copy = Layout.Clone();
        change(copy);
        Commit(copy);
    }

    /// <summary>새 이미지를 고른다: 보관함으로 복사하고 창을 이미지 비율에 맞춘다. 열 수 없는 파일이면 false.</summary>
    public bool SetImage(string file)
    {
        if (ReadSize(file) is not { } size || size.Width <= 0 || size.Height <= 0)
        {
            Error = Localizer.Instance.Format("Image.Error.Unreadable", Path.GetFileName(file));
            LayoutChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
        var stored = store.Import(file);
        var (workWidth, workHeight) = WorkArea();
        Update(l =>
        {
            l.ImagePath = stored;
            l.ImageName = Path.GetFileName(file);
            l.Visible = true;
            FitSize(l, (double)size.Width / size.Height, workWidth, workHeight);
        });
        return true;
    }

    public void RemoveImage() => Update(l =>
    {
        l.ImagePath = null;
        l.ImageName = null;
    });

    /// <summary>너비를 바꾸고 높이는 이미지 비율대로.</summary>
    public void SetWidth(double width) => Update(l =>
    {
        var aspect = l.Height > 0 ? l.Width / l.Height : 1;
        l.Width = Math.Max(ImageWidgetLayout.MinSize, width);
        l.Height = Math.Max(ImageWidgetLayout.MinSize, l.Width / aspect);
    });

    public void SetEditMode(bool enabled)
    {
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>이미지를 한 번 해석해서 크기를 얻는다 (회전 정보는 반영하지 않음). 이미지가 아니면 null.</summary>
    private static (int Width, int Height)? ReadSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var bitmap = new Bitmap(stream);
            return (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        }
        catch (Exception)
        {
            return null; // 손상됐거나 지원하지 않는 형식
        }
    }

    /// <summary>
    /// 이미지 비율에 맞는 창 크기. 지금 너비를 유지하되 화면의 60%를 넘지 않게 한다.
    /// </summary>
    internal static void FitSize(ImageWidgetLayout l, double aspect, double workWidth, double workHeight)
    {
        var width = l.Width > 0 ? l.Width : ImageWidgetLayout.DefaultWidth;
        var height = width / aspect;
        if (height > workHeight * 0.6)
        {
            height = workHeight * 0.6;
            width = height * aspect;
        }
        if (width > workWidth * 0.6)
        {
            width = workWidth * 0.6;
            height = width / aspect;
        }
        var grow = Math.Max(1, ImageWidgetLayout.MinSize / Math.Min(width, height));
        l.Width = width * grow;
        l.Height = height * grow;
    }

    private void Commit(ImageWidgetLayout layout)
    {
        var imageChanged = !string.Equals(layout.ImagePath, Layout.ImagePath, StringComparison.OrdinalIgnoreCase);
        settings.Current.ImageWidget = layout;
        settings.Save();
        if (imageChanged)
        {
            Error = null;
            store.RemoveUnused(layout.ImagePath); // 예전 이미지 복사본 정리 (프리셋에는 따로 복사본이 있다)
        }
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>위젯 창에 레이아웃을 반영한다. 창은 세션 2에서 생긴다.</summary>
    private void ApplyToWindow()
    {
        logger.LogDebug("Image widget layout changed (no window yet)");
    }
}
