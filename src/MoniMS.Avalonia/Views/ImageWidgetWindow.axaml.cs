using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using MoniMS.Avalonia.Imaging;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Views;

/// <summary>
/// 사진/GIF 위젯 창 (WPF ImageWidgetWindow를 옮긴 것). 이미지는 창 크기에 맞춰 늘어나고 줄어든다.
/// 편집 모드에서는 안쪽을 끌면 이동, 가장자리를 끌면 크기 조절(이미지 비율 유지).
/// 위치·크기·OS 창 기능은 ImageWidgetController가 정한다.
/// </summary>
/// <remarks>
/// 크기 조절은 OS에 맡기지 않고 포인터 이벤트로 직접 한다 (리눅스에서도 같은 코드).
/// OS의 크기 조절은 화면 가장자리로 끌 때 반쪽 화면/최대화로 스냅되어 비율이 깨진다 (WPF와 같은 이유).
/// </remarks>
// _drag는 창이 닫힐 때(Closed) 해제한다. 창 자체는 IDisposable이 아니다.
#pragma warning disable CA1001
public partial class ImageWidgetWindow : Window
#pragma warning restore CA1001
{
    private static readonly IBrush EditBackground = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0, 0, 0));
    private static readonly IBrush NoBackground = new ImmutableSolidColorBrush(Colors.Transparent);

    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _rescaleTimer;
    private readonly DispatcherTimer _coverTimer;

    /// <summary>편집 모드의 이동·크기 조절 (비율을 지킨다).</summary>
    private readonly WidgetEditDrag _drag;

    /// <summary>불러온 원본 (크기를 바꿀 때 다시 맞추는 기준). 이 창이 해제한다.</summary>
    private LoadedImage? _image;

    /// <summary>실제로 보여주는 프레임 (애니메이션이면 창 픽셀 크기에 미리 맞춘 것, 아니면 _image). 이 창이 해제한다.</summary>
    private LoadedImage? _display;

    /// <summary>지금 백그라운드에서 맞추고 있는 작업과 그 원본 (그사이 원본을 바로 해제하지 않도록).</summary>
    private Task? _scaling;
    private LoadedImage? _scalingSource;

    private int _frame;
    private int _rescaleVersion;
    private bool _editMode;
    private bool _paused;
    private bool _covered;

    public ImageWidgetWindow()
    {
        InitializeComponent();
        _drag = new WidgetEditDrag(this, (start, edge, dx, dy, scale) =>
        {
            var aspect = AspectRatio > 0 ? AspectRatio : (double)Math.Max(1, start.Width) / Math.Max(1, start.Height);
            return WidgetResize.Rect(start, edge, dx, dy, aspect, ImageWidgetLayout.MinSize * scale);
        });
        _drag.Changed += (_, _) => MovedOrResized?.Invoke(this, EventArgs.Empty);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => NextFrame();
        // 크기 조절이 끝나고 잠시 뒤 프레임을 새 크기로 다시 맞춘다 (조절하는 동안은 실시간 보간)
        _rescaleTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _rescaleTimer.Tick += (_, _) =>
        {
            _rescaleTimer.Stop();
            _ = RescaleNowAsync();
        };
        // 다른 창에 완전히 가려졌는지 가끔 확인 → 가려졌으면 재생을 멈춘다
        _coverTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _coverTimer.Tick += (_, _) => CheckCovered();
        SizeChanged += (_, _) => ScheduleRescale();
        ScalingChanged += (_, _) => ScheduleRescale();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _rescaleTimer.Stop();
            _coverTimer.Stop();
            ShowImage(null); // 프레임 메모리 해제
            _drag.Dispose();
        };
    }

    /// <summary>편집 모드에서 창이 옮겨졌거나(끄는 동안 여러 번) 크기 조절을 마쳤을 때.</summary>
    public event EventHandler? MovedOrResized;

    /// <summary>이미지의 가로/세로 비율 (크기 조절 시 유지). 이미지가 없으면 0.</summary>
    public double AspectRatio => _image?.AspectRatio ?? 0;

    /// <summary>다른 창이 이 창을 통째로 가렸는지. 편집 모드에서는 부르지 않는다. null이면 가려지지 않은 것으로 본다.</summary>
    public Func<bool>? IsCovered { get; set; }

    /// <summary>테스트용: 지금 프레임 번호.</summary>
    internal int FrameIndex => _frame;

    /// <summary>테스트용: 프레임 타이머가 도는지. (AvaloniaObject.IsAnimating(속성) 메서드와 이름이 같아 new로 가린다)</summary>
    internal new bool IsAnimating => _timer.IsEnabled;

    /// <summary>테스트용: 다음 프레임까지의 간격.</summary>
    internal TimeSpan FrameInterval => _timer.Interval;

    /// <summary>테스트용: 가려짐 확인 타이머가 도는지와 그 간격.</summary>
    internal bool IsCheckingCover => _coverTimer.IsEnabled;

    internal TimeSpan CoverCheckInterval => _coverTimer.Interval;

    /// <summary>테스트용: 실제로 그리는 프레임.</summary>
    internal LoadedImage? Display => _display;

    /// <summary>테스트용: 가장자리 위에서 보이는 크기 조절 커서 종류. 안쪽이거나 편집 모드가 아니면 null.</summary>
    internal StandardCursorType? EdgeCursor => _drag.EdgeCursor;

    /// <summary>이미지를 바꾼다. 예전 이미지와 그 이미지로 미리 맞춘 프레임은 이 창이 해제한다.</summary>
    public void ShowImage(LoadedImage? image)
    {
        _timer.Stop();
        _rescaleTimer.Stop();
        var (oldImage, oldDisplay) = (_image, _display);
        _image = image;
        _display = image;
        _frame = 0;
        _rescaleVersion++; // 진행 중인 다시 맞추기 결과는 버린다
        PictureImage.Source = image?.First;
        // 사진은 축소해도 선명한 고품질 보간. 애니메이션은 창 크기에 맞춘 프레임이 준비될 때까지 가벼운 보간.
        RenderOptions.SetBitmapInterpolationMode(PictureImage,
            image?.IsAnimated == true ? BitmapInterpolationMode.LowQuality : BitmapInterpolationMode.HighQuality);
        if (!ReferenceEquals(oldDisplay, oldImage) && !ReferenceEquals(oldDisplay, image))
            Release(oldDisplay);
        if (!ReferenceEquals(oldImage, image))
            Release(oldImage);
        UpdateAnimation();
        if (image?.IsAnimated == true)
            ScheduleRescale();
    }

    public void ApplyAppearance(double opacity, double cornerRadius)
    {
        Picture.Opacity = Math.Clamp(opacity, 0.1, 1);
        var radius = new CornerRadius(Math.Max(0, cornerRadius));
        Picture.CornerRadius = radius;
        EditFrame.CornerRadius = radius;
    }

    public void SetEditMode(bool enabled, Color accent)
    {
        _drag.IsEditMode = enabled;
        _editMode = enabled;
        var brush = new ImmutableSolidColorBrush(accent);
        EditFrame.BorderBrush = brush;
        EditLabel.Background = brush;
        EditGrip.Fill = brush;
        EditOverlay.IsVisible = enabled;
        Root.Background = enabled ? EditBackground : NoBackground;
    }

    /// <summary>화면 잠금 등으로 보이지 않을 때 애니메이션을 멈춘다.</summary>
    public void SetPaused(bool paused)
    {
        _paused = paused;
        UpdateAnimation();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            UpdateAnimation();
    }

    // ---------------- 애니메이션 ----------------

    private void UpdateAnimation()
    {
        var active = _image is { IsAnimated: true } && IsVisible && !_paused;
        if (active && !_coverTimer.IsEnabled)
            _coverTimer.Start();
        else if (!active)
            _coverTimer.Stop();

        var run = active && !_covered;
        if (run && !_timer.IsEnabled)
        {
            _timer.Interval = _display!.Delays[_frame];
            _timer.Start();
        }
        else if (!run)
        {
            _timer.Stop();
        }
    }

    /// <summary>가려짐 확인 타이머가 부른다 (테스트도 직접 부른다).</summary>
    internal void CheckCovered()
    {
        var covered = !_editMode && IsCovered?.Invoke() == true;
        if (covered == _covered)
            return;
        _covered = covered;
        UpdateAnimation();
    }

    /// <summary>프레임 타이머가 부른다 (테스트도 직접 부른다).</summary>
    internal void NextFrame()
    {
        if (_display is not { IsAnimated: true } display)
            return;
        _frame = (_frame + 1) % display.Frames.Count;
        PictureImage.Source = display.Frames[_frame];
        _timer.Interval = display.Delays[_frame];
    }

    private void ScheduleRescale()
    {
        if (_image is not { IsAnimated: true })
            return;
        RenderOptions.SetBitmapInterpolationMode(PictureImage, BitmapInterpolationMode.LowQuality);
        _rescaleTimer.Stop();
        _rescaleTimer.Start();
    }

    /// <summary>
    /// 애니메이션 프레임을 지금 창의 픽셀 크기로 맞춘다 (백그라운드). 그러면 프레임마다 보간하지 않고 그대로 그린다.
    /// 그사이 다른 이미지나 크기로 바뀌면(버전 번호) 결과를 버린다. 다시 맞추기 타이머가 부르고, 테스트도 직접 부른다.
    /// </summary>
    internal async Task RescaleNowAsync()
    {
        if (_image is not { IsAnimated: true } image || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;
        var scale = RenderScaling;
        int width = (int)Math.Round(Bounds.Width * scale), height = (int)Math.Round(Bounds.Height * scale);
        var version = ++_rescaleVersion;
        LoadedImage? scaled;
        var task = Task.Run(() => ImageLoader.ScaleFrames(image, width, height));
        // 같은 원본을 맞추는 앞 작업이 아직 돌고 있으면 원본은 둘 다 끝난 뒤에 해제해야 한다
        _scaling = _scaling is { IsCompleted: false } running && ReferenceEquals(_scalingSource, image)
            ? Task.WhenAll(running, task)
            : task;
        _scalingSource = image;
        try
        {
            scaled = await task;
        }
        catch (Exception)
        {
            scaled = null; // 맞추지 못하면 원래 프레임을 실시간 보간
        }
        finally
        {
            if (_scaling is { IsCompleted: true })
            {
                _scaling = null;
                _scalingSource = null;
            }
        }

        if (version != _rescaleVersion || !ReferenceEquals(image, _image))
        {
            // 그사이 다른 이미지나 크기로 바뀜. 원본과 같은 객체가 돌아왔으면 해제하지 않는다.
            if (scaled is not null && !ReferenceEquals(scaled, image))
                scaled.Dispose();
            return;
        }
        var old = _display;
        _display = scaled ?? image;
        PictureImage.Source = _display.Frames[_frame];
        if (old is not null && !ReferenceEquals(old, image) && !ReferenceEquals(old, _display))
            old.Dispose();
        // 1:1이면 보간이 필요 없다. 메모리 때문에 못 맞췄으면 실시간 보간.
        RenderOptions.SetBitmapInterpolationMode(PictureImage,
            scaled is null ? BitmapInterpolationMode.LowQuality : BitmapInterpolationMode.None);
    }

    /// <summary>이미지를 해제한다. 백그라운드에서 맞추는 중인 원본이면 그 작업이 끝난 뒤에 해제한다.</summary>
    private void Release(LoadedImage? image)
    {
        if (image is null)
            return;
        if (_scaling is { IsCompleted: false } scaling && ReferenceEquals(image, _scalingSource))
            scaling.ContinueWith(_ => image.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        else
            image.Dispose();
    }

    // ---------------- 이동·크기 조절 (편집 모드) ----------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag.OnPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _drag.OnMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag.OnReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag.OnCaptureLost();
    }
}
