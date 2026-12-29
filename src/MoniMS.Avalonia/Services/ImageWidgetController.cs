using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 사진/GIF 위젯 창의 생명주기와 레이아웃 (WPF ImageWidgetController를 옮긴 것). 현재 레이아웃의 원본은
/// AppSettings.ImageWidget이고, 이미지 파일은 ImageStore(앱 데이터 폴더의 images)에 복사해 둔 것을 쓴다.
/// 설정 파일의 위치·크기는 WPF와 같은 DIP이고, 창 위치(물리 픽셀)와는 WidgetPlacement로만 바꾼다.
/// </summary>
public sealed class ImageWidgetController : IImageWidgetHost, IDisposable
{
    /// <summary>모니터 구성이 바뀌어도 화면에 남겨 둘 크기 (DIP, WPF와 같음).</summary>
    private const double KeepVisible = 48;

    private static readonly WidgetWindowOptions WindowOptions = new(false);

    private readonly ISettingsStore _settings;
    private readonly ImageStore _store;
    private readonly ImageLoader _loader;
    private readonly IThemeService _theme;
    private readonly IWidgetWindowPlatform _platform;
    private readonly ILogger<ImageWidgetController> _logger;
    private ImageWidgetWindow? _window;
    private WidgetWindowHost? _host;

    /// <summary>끄는 동안 위치가 계속 바뀌므로 멈춘 뒤 한 번 저장한다.</summary>
    private readonly DelayedSave _moveSave;

    /// <summary>우리가 창을 놓는 중 (이때 온 위치 변경 알림은 사용자의 이동이 아니다).</summary>
    private bool _placing;

    /// <summary>창에 보이고 있거나 불러오는 중인 이미지 경로.</summary>
    private string? _loadedPath;
    private int _loadVersion;
    private bool _locked;
    private bool _disposed;

    /// <summary>앱이 끝나면서 창을 닫는 중이면 다시 만들지 않는다.</summary>
    private bool _appShuttingDown;

    public ImageWidgetController(ISettingsStore settings, ImageStore store, ImageLoader loader, IThemeService theme,
        IWidgetWindowPlatform platform, ILogger<ImageWidgetController> logger)
    {
        _settings = settings;
        _store = store;
        _loader = loader;
        _theme = theme;
        _platform = platform;
        _logger = logger;
        _moveSave = new DelayedSave(SaveMove);
        // 둘 다 아무 스레드에서나 온다
        _platform.DesktopRestarted += OnDesktopRestarted;
        _platform.SessionLockChanged += OnSessionLockChanged;
    }

    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    /// <summary>테스트용: 늦게 끝나 버린 불러오기 결과 (버린 직후 해제된 것).</summary>
    internal event EventHandler<LoadedImage>? LoadDiscarded;

    public ImageWidgetLayout Layout => _settings.Current.ImageWidget;

    public bool IsEditMode { get; private set; }

    /// <summary>마지막으로 이미지를 열지 못한 이유 (설정 창 표시용). 정상이면 null.</summary>
    public string? Error { get; private set; }

    /// <summary>테스트용: 마지막으로 시작한 이미지 불러오기.</summary>
    internal Task? PendingLoad { get; private set; }

    /// <summary>테스트용: 지금 창.</summary>
    internal ImageWidgetWindow? Window => _window;

    /// <summary>테스트용: 창의 화면 정보 대신 쓸 화면 목록.</summary>
    internal Func<IReadOnlyList<ScreenArea>>? ScreensOverride { get; set; }

    /// <summary>우리가 닫지 않았는데 창이 닫혔을 때 다시 만들기까지 (테스트에서 줄인다).</summary>
    internal TimeSpan RecreateDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>앱 시작 때 부른다: 없어진 이미지 경로를 지우고, 숨긴 창을 만들어 레이아웃을 적용한다.</summary>
    public void Initialize()
    {
        if (Layout.ImagePath is { } path && !File.Exists(path))
        {
            _logger.LogWarning("Image widget image is missing: {Path}", path);
            Layout.ImagePath = null;
            _settings.Save();
        }
        CreateWindow();
        ApplyToWindow();
    }

    public ImageWidgetLayout GetCurrentLayout() => Layout.Clone();

    /// <summary>프리셋 적용: 이미지(프리셋 폴더 안의 파일)는 보관함으로 복사해서 쓴다 (프리셋을 지워도 남도록).</summary>
    public void ApplyLayout(ImageWidgetLayout layout)
    {
        var copy = layout.Clone();
        if (copy.ImagePath is { } path)
            copy.ImagePath = File.Exists(path) ? _store.Import(path) : null;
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
        // 크기는 회전(EXIF)을 반영한 화면 방향 기준
        if (_loader.ReadSize(file) is not { } size || size.Width <= 0 || size.Height <= 0)
        {
            Error = Localizer.Instance.Format("Image.Error.Unreadable", Path.GetFileName(file));
            LayoutChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
        var stored = _store.Import(file);
        var (workWidth, workHeight) = PrimaryWorkAreaDips();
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
        if (!enabled)
            _moveSave.Flush(); // 방금 옮긴 위치를 쓰고, 아래 ApplyToWindow도 그 위치에 놓는다
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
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
        _settings.Current.ImageWidget = layout;
        _settings.Save();
        if (imageChanged)
        {
            Error = null;
            _store.RemoveUnused(layout.ImagePath); // 예전 이미지 복사본 정리 (프리셋에는 따로 복사본이 있다)
        }
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>화면 목록. 창이 없거나 화면 정보가 없으면 빈 목록(Core가 1920×1080 주 화면으로 본다).</summary>
    private IReadOnlyList<ScreenArea> CurrentScreens() => ScreensOverride?.Invoke() ?? ScreenAreas.From(_window?.Screens);

    /// <summary>주 화면 작업 영역의 크기 (DIP = 픽셀 / 배율).</summary>
    private (double Width, double Height) PrimaryWorkAreaDips()
    {
        var primary = WidgetPlacement.Primary(CurrentScreens());
        return (primary.WorkArea.Width / primary.Scale, primary.WorkArea.Height / primary.Scale);
    }

    /// <summary>WPF와 같은 순서: 숨기기/크기 → 위치 → 모양·편집 표시 → 보이기 → 클릭 통과 → 이미지 불러오기.</summary>
    private void ApplyToWindow()
    {
        if (_window is not { } w || _host is not { } host)
            return;
        var layout = Layout;
        if (!layout.HasImage || !layout.Visible)
        {
            w.Hide();
            if (!layout.HasImage)
            {
                _loadVersion++; // 불러오는 중이던 이미지는 버린다
                PendingLoad = null;
                w.ShowImage(null); // 메모리 해제
                _loadedPath = null;
            }
            return;
        }

        w.Width = Math.Max(ImageWidgetLayout.MinSize, layout.Width);
        w.Height = Math.Max(ImageWidgetLayout.MinSize, layout.Height);

        var screens = CurrentScreens();
        var primary = WidgetPlacement.Primary(screens);
        if (double.IsNaN(layout.Left) || double.IsNaN(layout.Top))
        {
            // 처음: 주 화면 작업 영역 가운데 (DIP)
            var work = primary.WorkArea;
            layout.Left = work.Left / primary.Scale + (work.Width / primary.Scale - w.Width) / 2;
            layout.Top = work.Top / primary.Scale + (work.Height / primary.Scale - w.Height) / 2;
            _settings.Save();
        }
        // 모니터 구성이 바뀌어 화면 밖으로 나가는 경우 방지
        var (x, y) = WidgetPlacement.ToPixels(layout.Left, layout.Top, screens);
        var (cx, cy) = WidgetPlacement.Clamp(x, y, screens, (int)Math.Round(KeepVisible * primary.Scale));
        _placing = true;
        try
        {
            w.Position = new PixelPoint(cx, cy);
        }
        finally
        {
            _placing = false;
        }

        var accent = _theme.GetAccentColor();
        w.ApplyAppearance(layout.Opacity, layout.CornerRadius);
        w.SetEditMode(IsEditMode, Color.FromRgb(accent.R, accent.G, accent.B));
        if (!w.IsVisible)
            w.Show();
        host.ClickThrough = !IsEditMode; // 편집 모드에서만 잡을 수 있다

        if (!string.Equals(_loadedPath, layout.ImagePath, StringComparison.OrdinalIgnoreCase))
            PendingLoad = LoadAsync(layout.ImagePath!);
    }

    /// <summary>이미지 디코딩(큰 GIF는 수백 ms)은 백그라운드에서. 그사이 다른 이미지로 바뀌거나 창이 바뀌면 버린다.</summary>
    private async Task LoadAsync(string path)
    {
        _loadedPath = path;
        var version = ++_loadVersion;
        var requestedBy = _window;
        LoadedImage? image = null;
        try
        {
            image = await _loader.LoadAsync(path);
            if (_disposed || version != _loadVersion || _window is not { } window || !ReferenceEquals(window, requestedBy))
            {
                if (image is not null)
                {
                    image.Dispose();
                    LoadDiscarded?.Invoke(this, image);
                }
                return;
            }

            if (image is null)
            {
                Error = Localizer.Instance.Format("Image.Error.LoadFailed", Layout.ImageName ?? Path.GetFileName(path));
                _logger.LogWarning("Image widget could not open {Path}", path);
                _loadedPath = null;
                window.ShowImage(null);
                window.Hide();
                LayoutChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            window.ShowImage(image); // 이제 창이 이미지를 해제한다
            var shown = image;
            image = null;
            _logger.LogInformation("Image widget showing {Name}: {W}x{H}, {Frames} frame(s)",
                Layout.ImageName, shown.First.PixelSize.Width, shown.First.PixelSize.Height, shown.Frames.Count);

            // 저장된 크기가 이미지 비율과 다르면 (예: 이미지만 바뀐 설정 파일) 높이를 맞춘다
            var height = Layout.Width / shown.AspectRatio;
            if (Math.Abs(height - Layout.Height) > 1)
            {
                Layout.Height = height;
                _settings.Save();
                window.Height = Math.Max(ImageWidgetLayout.MinSize, height);
                LayoutChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            image?.Dispose();
            _logger.LogWarning(ex, "Image widget failed to show {Path}", path);
        }
    }

    private void CreateWindow()
    {
        var window = new ImageWidgetWindow();
        var host = new WidgetWindowHost(window, _platform, WindowOptions, _logger);
        window.IsCovered = host.IsOccluded;
        window.SetPaused(_locked);
        window.MovedOrResized += OnMovedOrResized;
        window.Screens.Changed += OnScreensChanged;
        window.Closing += OnWindowClosing;
        window.Closed += OnWindowClosed;
        _window = window;
        _host = host;
        _loadedPath = null; // 새 창에는 이미지를 다시 불러온다
    }

    /// <summary>
    /// 창을 떼어 낸다. 닫는 것은 부른 쪽이 한다.
    /// 연결(host)은 창이 닫힐 때 스스로 OS 상태를 지우고 끊으므로 여기서 Dispose하지 않는다.
    /// </summary>
    private void DetachWindow(ImageWidgetWindow window)
    {
        window.MovedOrResized -= OnMovedOrResized;
        window.Screens.Changed -= OnScreensChanged;
        window.Closing -= OnWindowClosing;
        window.Closed -= OnWindowClosed;
        if (ReferenceEquals(_window, window))
        {
            _window = null;
            _host = null;
            _loadedPath = null;
        }
    }

    /// <summary>
    /// 편집 모드에서 옮기거나(끄는 동안 여러 번) 크기를 바꿨다: 레이아웃은 바로 고치고(WPF와 같은 DIP),
    /// 설정 파일은 멈춘 뒤 한 번 쓴다. 우리가 창을 놓는 중이면 무시한다.
    /// </summary>
    private void OnMovedOrResized(object? sender, EventArgs e)
    {
        if (_placing || _window is not { } window)
            return;
        var (left, top) = WidgetPlacement.ToDips(window.Position.X, window.Position.Y, CurrentScreens());
        var l = Layout;
        l.Left = left;
        l.Top = top;
        l.Width = Math.Max(ImageWidgetLayout.MinSize, window.Width);
        l.Height = Math.Max(ImageWidgetLayout.MinSize, window.Height);
        _moveSave.Schedule();
    }

    /// <summary>옮긴 위치·크기를 설정 파일에 쓴다.</summary>
    private void SaveMove()
    {
        _settings.Save();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>모니터 구성이 바뀌면 화면 밖으로 나가지 않게 다시 놓는다 (WPF DisplaySettingsChanged와 같음).</summary>
    private void OnScreensChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (!_disposed)
                ApplyToWindow();
        }, "replace after display change"), DispatcherPriority.Background);

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason == WindowCloseReason.ApplicationShutdown)
            _appShuttingDown = true;
    }

    /// <summary>
    /// 우리가 닫지 않았는데 창이 닫혔다 (예: Windows에서 소유자인 바탕화면 창이 explorer 재시작으로 사라짐). 잠시 뒤 다시 만든다.
    /// </summary>
    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is ImageWidgetWindow window)
            DetachWindow(window);
        if (_disposed || _appShuttingDown)
            return;
        _logger.LogInformation("Image widget window was closed; recreating (explorer restart?)");
        DispatcherTimer.RunOnce(() => Safe(() =>
        {
            if (_disposed || _window is not null)
                return;
            CreateWindow();
            ApplyToWindow();
        }, "recreate after close"), RecreateDelay);
    }

    /// <summary>바탕화면 셸이 다시 시작됨: 창을 닫고 새로 만들어 새 바탕화면에 붙인다.</summary>
    private void OnDesktopRestarted(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (_disposed || _window is not { } old)
                return;
            _logger.LogInformation("Desktop restarted; recreating the image widget window");
            DetachWindow(old);
            old.Close();
            CreateWindow();
            ApplyToWindow();
        }, "recreate after desktop restart"), DispatcherPriority.Background);

    /// <summary>화면이 잠기면 GIF 재생을 멈춘다 (보이지도 않는데 CPU를 쓰지 않도록).</summary>
    private void OnSessionLockChanged(object? sender, bool locked) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            _locked = locked;
            if (!_disposed)
                _window?.SetPaused(locked);
        }, "pause on session lock"));

    /// <summary>이벤트에서 부르는 작업은 예외를 밖으로 내지 않는다 (로그만 남긴다).</summary>
    private void Safe(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Image widget {What} failed", what);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _moveSave.Flush(); // 아직 쓰지 않은 이동
        _loadVersion++; // 불러오는 중이던 이미지는 버린다
        _platform.DesktopRestarted -= OnDesktopRestarted;
        _platform.SessionLockChanged -= OnSessionLockChanged;
        if (_window is { } window)
        {
            DetachWindow(window);
            window.Close(); // 창이 닫히면서 이미지를 해제한다
        }
    }
}
