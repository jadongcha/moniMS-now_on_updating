using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 위젯 창 하나의 생명주기. 강조색·바탕화면 셸 재시작·화면 구성 변경에 맞춰 다시 적용하고,
/// 우리가 닫지 않았는데 창이 닫히면 잠시 뒤 다시 만든다 (InfoWidgetController와 같은 흐름).
/// 파생 클래스는 창을 만들고(<see cref="CreateWindowCore"/>) 레이아웃을 적용한다(<see cref="ApplyToWindow"/>).
/// </summary>
/// <remarks>
/// <see cref="Initialize"/> 전에는 창을 만들지 않고 아무 이벤트에도 반응하지 않는다.
/// 창은 <see cref="ApplyToWindow"/>가 <see cref="EnsureWindow"/>로 필요할 때 만든다.
/// </remarks>
public abstract class WidgetControllerBase<TWindow> : IDisposable where TWindow : Window
{
    /// <summary>모니터 구성이 바뀌어도 화면에 남겨 둘 크기 (DIP).</summary>
    private const double KeepVisible = 80;

    private readonly IWidgetWindowPlatform _platform;
    private readonly IThemeService _theme;
    private readonly WidgetWindowOptions _options;
    private readonly ILogger _logger;
    private bool _disposed;

    /// <summary>앱이 끝나면서 창을 닫는 중이면 다시 만들지 않는다.</summary>
    private bool _appShuttingDown;

    protected WidgetControllerBase(IWidgetWindowPlatform platform, IThemeService theme, WidgetWindowOptions options,
        ILogger logger)
    {
        _platform = platform;
        _theme = theme;
        _options = options;
        _logger = logger;
        // 둘 다 아무 스레드에서나 온다
        _theme.AccentColorChanged += OnAccentColorChanged;
        _platform.DesktopRestarted += OnDesktopRestarted;
    }

    /// <summary>지금 창. 아직 만들지 않았거나 닫혔으면 null.</summary>
    protected TWindow? Window { get; private set; }

    protected WidgetWindowHost? Host { get; private set; }

    protected bool IsInitialized { get; private set; }

    /// <summary>
    /// 컨트롤러가 창을 놓는 중. 편집 모드에서는 창이 위치 변경을 사용자의 이동으로 알리므로,
    /// 이때 온 알림은 저장하지 않는다 (화면 밖으로 나가지 않게 당겨 놓은 위치로 저장된 값을 바꾸지 않도록).
    /// </summary>
    protected bool IsPlacing { get; private set; }

    /// <summary>테스트용: 창의 화면 정보 대신 쓸 화면 목록.</summary>
    internal Func<IReadOnlyList<ScreenArea>>? ScreensOverride { get; set; }

    /// <summary>우리가 닫지 않았는데 창이 닫혔을 때 다시 만들기까지 (테스트에서 줄인다).</summary>
    internal TimeSpan RecreateDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>창 인스턴스를 만든다 (연결·이벤트 구독은 이 클래스가 한다).</summary>
    protected abstract TWindow CreateWindowCore();

    /// <summary>레이아웃을 창에 적용한다. 창이 필요하면 <see cref="EnsureWindow"/>로 만든다. <see cref="IsInitialized"/> 전에는 아무것도 하지 않는다.</summary>
    protected abstract void ApplyToWindow();

    /// <summary>창이 사라졌다 (닫혔거나 다시 만들려고 떼어 냈거나 컨트롤러가 끝남). 창에 붙은 것을 멈출 때 쓴다.</summary>
    protected virtual void OnWindowGone()
    {
    }

    /// <summary>창이 없으면 만들어 연결한다.</summary>
    protected TWindow EnsureWindow()
    {
        if (Window is { } existing)
            return existing;
        var window = CreateWindowCore();
        Host = new WidgetWindowHost(window, _platform, _options, _logger);
        window.Screens.Changed += OnScreensChanged;
        window.Closing += OnWindowClosing;
        window.Closed += OnWindowClosed;
        Window = window;
        return window;
    }

    /// <summary>화면 목록. 창이 없거나 화면 정보가 없으면 빈 목록(Core가 1920×1080 주 화면으로 본다).</summary>
    protected IReadOnlyList<ScreenArea> CurrentScreens() => ScreensOverride?.Invoke() ?? ScreenAreas.From(Window?.Screens);

    /// <summary>DIP 위치를 픽셀로 바꿔 창을 놓는다. 화면 밖으로 나가지 않게 일부(80 DIP)는 남긴다.</summary>
    protected void PlaceWindow(double left, double top)
    {
        if (Window is not { } window)
            return;
        var screens = CurrentScreens();
        var primary = WidgetPlacement.Primary(screens);
        var (x, y) = WidgetPlacement.ToPixels(left, top, screens);
        var (cx, cy) = WidgetPlacement.Clamp(x, y, screens, (int)Math.Round(KeepVisible * primary.Scale));
        IsPlacing = true;
        try
        {
            window.Position = new PixelPoint(cx, cy);
        }
        finally
        {
            IsPlacing = false;
        }
    }

    /// <summary>이벤트에서 부르는 작업은 예외를 밖으로 내지 않는다 (로그만 남긴다).</summary>
    protected void Safe(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Widget {What} failed", what);
        }
    }

    /// <summary>앱 시작 때 부른다. 이때부터 창을 만들고 이벤트에 반응한다.</summary>
    public void Initialize()
    {
        IsInitialized = true;
        ApplyToWindow();
    }

    /// <summary>
    /// 창을 떼어 낸다. 닫는 것은 부른 쪽이 한다.
    /// 연결(host)은 창이 닫힐 때 스스로 OS 상태를 지우고 끊으므로 여기서 Dispose하지 않는다.
    /// </summary>
    private void DetachWindow(TWindow window)
    {
        window.Screens.Changed -= OnScreensChanged;
        window.Closing -= OnWindowClosing;
        window.Closed -= OnWindowClosed;
        if (!ReferenceEquals(Window, window))
            return;
        Window = null;
        Host = null;
        OnWindowGone();
    }

    /// <summary>모니터 구성이 바뀌면 화면 밖으로 나가지 않게 다시 놓는다.</summary>
    private void OnScreensChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (!_disposed && IsInitialized)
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
        if (sender is TWindow window)
            DetachWindow(window);
        if (_disposed || _appShuttingDown)
            return;
        _logger.LogInformation("Widget window was closed; recreating (explorer restart?)");
        DispatcherTimer.RunOnce(() => Safe(() =>
        {
            if (_disposed || Window is not null)
                return;
            ApplyToWindow();
        }, "recreate after close"), RecreateDelay);
    }

    /// <summary>바탕화면 셸이 다시 시작됨: 창을 닫고 새로 만들어 새 바탕화면에 붙인다.</summary>
    private void OnDesktopRestarted(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (_disposed || !IsInitialized || Window is not { } old)
                return;
            _logger.LogInformation("Desktop restarted; recreating the widget window");
            DetachWindow(old);
            old.Close();
            ApplyToWindow();
        }, "recreate after desktop restart"));

    /// <summary>OS 강조색이 바뀌면 위젯 색도 따라간다.</summary>
    private void OnAccentColorChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (!_disposed && IsInitialized)
                ApplyToWindow();
        }, "restyle after accent change"));

    public virtual void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _theme.AccentColorChanged -= OnAccentColorChanged;
        _platform.DesktopRestarted -= OnDesktopRestarted;
        if (Window is { } window)
        {
            DetachWindow(window);
            window.Close();
        }
        GC.SuppressFinalize(this);
    }
}
