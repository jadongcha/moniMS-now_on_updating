using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.ViewModels;

/// <summary>설정 창 "Image widget" 탭: 사진/GIF 고르기, 표시, 이동·크기 조절, 크기·불투명도·모서리.</summary>
public sealed partial class ImageWidgetViewModel : ObservableObject
{
    private readonly ImageWidgetController _widget;
    private readonly IDialogService _dialogs;
    private bool _loading;
    private string? _thumbnailPath;

    /// <param name="maxWidth">크기 슬라이더 최댓값. 앱에서는 가상 화면 너비를 넘긴다 (화면 정보를 테스트에서 쓰지 않으려고 인자로 받음).</param>
    public ImageWidgetViewModel(ImageWidgetController widget, IDialogService dialogs, double maxWidth)
    {
        _widget = widget;
        _dialogs = dialogs;
        MaxWidth = Math.Max(800, maxWidth);
        Load();
        _widget.LayoutChanged += OnLayoutChanged;
    }

    /// <summary>창이 닫힐 때 호출 (이벤트 구독 해제).</summary>
    public void Detach() => _widget.LayoutChanged -= OnLayoutChanged;

    [ObservableProperty] private bool _hasImage;
    [ObservableProperty] private string _imageName = "";
    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private string? _error;

    [ObservableProperty] private bool _isShown;
    [ObservableProperty] private bool _editMode;
    [ObservableProperty] private double _imageWidth;
    [ObservableProperty] private double _imageHeight;
    [ObservableProperty] private double _imageOpacity;
    [ObservableProperty] private double _cornerRadius;

    /// <summary>크기 슬라이더 최댓값 (화면 너비).</summary>
    public double MaxWidth { get; }

    public string SizeText => $"{ImageWidth:0} × {ImageHeight:0}";

    private void OnLayoutChanged(object? sender, EventArgs e) => Load();

    private void Load()
    {
        _loading = true;
        var l = _widget.Layout;
        HasImage = l.HasImage;
        ImageName = l.ImageName ?? (l.ImagePath is null ? "" : Path.GetFileName(l.ImagePath));
        IsShown = l.Visible;
        EditMode = _widget.IsEditMode;
        ImageWidth = l.Width;
        ImageHeight = l.Height;
        ImageOpacity = l.Opacity;
        CornerRadius = l.CornerRadius;
        Error = _widget.Error;
        OnPropertyChanged(nameof(SizeText));
        if (!string.Equals(_thumbnailPath, l.ImagePath, StringComparison.OrdinalIgnoreCase))
        {
            _thumbnailPath = l.ImagePath;
            Thumbnail = l.ImagePath is null ? null : LoadThumbnail(l.ImagePath, 480);
        }
        _loading = false;
    }

    /// <summary>미리보기용 작은 그림. 파일은 메모리로 읽어서 잠그지 않는다. 열 수 없으면 null.</summary>
    private static Bitmap? LoadThumbnail(string path, int width)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    partial void OnIsShownChanged(bool value)
    {
        if (!_loading)
            _widget.Update(l => l.Visible = value);
    }

    partial void OnEditModeChanged(bool value)
    {
        if (!_loading)
            _widget.SetEditMode(value);
    }

    partial void OnImageWidthChanged(double value)
    {
        if (!_loading)
            _widget.SetWidth(value);
    }

    partial void OnImageOpacityChanged(double value)
    {
        if (!_loading)
            _widget.Update(l => l.Opacity = Math.Clamp(value, 0.1, 1));
    }

    partial void OnCornerRadiusChanged(double value)
    {
        if (!_loading)
            _widget.Update(l => l.CornerRadius = Math.Max(0, value));
    }

    [RelayCommand]
    private async Task ChooseImageAsync()
    {
        var file = await _dialogs.PickImageAsync();
        if (file is null)
            return;
        try
        {
            _widget.SetImage(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = Localizer.Instance.Format("Image.Error.CopyFailed", ex.Message);
        }
    }

    [RelayCommand]
    private void RemoveImage() => _widget.RemoveImage();
}
