using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 정보 위젯 창의 생명주기와 레이아웃을 관리한다 (WPF WidgetController를 옮긴 것).
/// 프리셋 서비스는 IWidgetLayoutHost로 이 클래스를 쓴다. 현재 레이아웃의 원본은 항상 AppSettings.Widget.
/// 설정 파일의 위치는 WPF와 같은 DIP이고, 창 위치(물리 픽셀)와는 WidgetPlacement로만 바꾼다.
/// </summary>
public sealed class InfoWidgetController : IWidgetLayoutHost, IDisposable
{
    /// <summary>첫 실행 때 화면 가장자리와의 간격 (DIP).</summary>
    private const double EdgeMargin = 24;

    /// <summary>모니터 구성이 바뀌어도 화면에 남겨 둘 크기 (DIP).</summary>
    private const double KeepVisible = 80;

    /// <summary>해상도·배율이 바뀐 뒤 크기를 한 번 더 맞추기까지 (WPF와 같음).</summary>
    private static readonly TimeSpan RefitDelay = TimeSpan.FromSeconds(1.5);

    private static readonly WidgetWindowOptions WindowOptions =
        new(Activatable: false, SnapInset: InfoWidgetWindow.CardMargin);

    private readonly ISettingsStore _settings;
    private readonly InfoWidgetViewModel _vm;
    private readonly IThemeService _theme;
    private readonly IWidgetWindowPlatform _platform;
    private readonly ILogger<InfoWidgetController> _logger;
    private InfoWidgetWindow? _window;
    private WidgetWindowHost? _host;
    private bool _disposed;

    /// <summary>끄는 동안 위치가 계속 바뀌므로 멈춘 뒤 한 번 저장한다.</summary>
    private readonly DelayedSave _moveSave;

    /// <summary>우리가 창을 놓는 중 (이때 온 위치 변경 알림은 사용자의 이동이 아니다).</summary>
    private bool _placing;

    /// <summary>앱이 끝나면서 창을 닫는 중이면 다시 만들지 않는다.</summary>
    private bool _appShuttingDown;
    private (int Width, int Height, double Scale)? _fitted;

    public InfoWidgetController(ISettingsStore settings, InfoWidgetViewModel vm, IThemeService theme,
        IWidgetWindowPlatform platform, ILogger<InfoWidgetController> logger)
    {
        _settings = settings;
        _vm = vm;
        _theme = theme;
        _platform = platform;
        _logger = logger;
        _moveSave = new DelayedSave(_settings.Save);
        // 둘 다 아무 스레드에서나 온다
        _theme.AccentColorChanged += OnAccentColorChanged;
        _platform.DesktopRestarted += OnDesktopRestarted;
    }

    /// <summary>레이아웃이 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public WidgetLayout Layout => _settings.Current.Widget;

    public bool IsEditMode => _vm.IsEditMode;

    /// <summary>테스트용: 지금 창.</summary>
    internal InfoWidgetWindow? Window => _window;

    /// <summary>우리가 닫지 않았는데 창이 닫혔을 때 다시 만들기까지 (테스트에서 줄인다).</summary>
    internal TimeSpan RecreateDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>창을 만들고 저장된 레이아웃을 적용한다 (예전 크기로 저장된 레이아웃은 지금 크기로 고쳐 저장).</summary>
    public void Initialize()
    {
        CreateWindow();
        ApplyLayout(Layout);
    }

    public WidgetLayout GetCurrentLayout() => Layout.Clone();

    public void ApplyLayout(WidgetLayout layout)
    {
        layout = layout.Clone();
        layout.UpgradeLegacySize(); // 예전 기본 너비로 저장된 프리셋도 지금 너비로
        _settings.Current.Widget = layout;
        _settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>현재 레이아웃 일부만 바꿀 때.</summary>
    public void Update(Action<WidgetLayout> change)
    {
        var copy = Layout.Clone();
        change(copy);
        ApplyLayout(copy);
    }

    public void SetEditMode(bool enabled)
    {
        if (!enabled)
            _moveSave.Flush(); // 방금 옮긴 위치를 쓰고, 아래 ApplyToWindow도 그 위치에 놓는다
        _vm.IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>WPF와 같은 순서: view model → 색·글꼴 → 크기 → 위치 → 보이기/숨기기 → 클릭 통과.</summary>
    private void ApplyToWindow()
    {
        if (_window is not { } window || _host is not { } host)
            return;
        var layout = Layout;

        _vm.ApplyLayout(layout);
        var accent = string.IsNullOrWhiteSpace(layout.AccentColor) ? _theme.GetAccentColor() : SafeParse(layout.AccentColor);
        // 편집 모드에선 완전 투명한 배경도 잡을 수 있도록 살짝 보이게 한다 (투명 픽셀은 마우스가 통과하므로)
        var bgOpacity = _vm.IsEditMode ? Math.Max(layout.Opacity, 0.35) : layout.Opacity;
        window.ApplyStyle(layout.Style, accent, bgOpacity);
        window.ApplyFont(layout.FontFamily);

        var firstRun = double.IsNaN(layout.Left) || double.IsNaN(layout.Top);
        FitToScreen(primary: firstRun);

        var screens = ScreenAreas.From(window.Screens);
        var primary = WidgetPlacement.Primary(screens);
        if (firstRun)
        {
            // 첫 실행: 주 화면 작업 영역 오른쪽 위
            var work = primary.WorkArea;
            Place(window, new PixelPoint(
                work.Right - Px(_vm.WindowWidth + EdgeMargin, primary.Scale),
                work.Top + Px(EdgeMargin, primary.Scale)));
        }
        else
        {
            // 모니터 구성이 바뀌어 화면 밖으로 나가는 경우 방지
            var (x, y) = WidgetPlacement.ToPixels(layout.Left, layout.Top, screens);
            var (cx, cy) = WidgetPlacement.Clamp(x, y, screens, Px(KeepVisible, primary.Scale));
            Place(window, new PixelPoint(cx, cy));
            FitToScreen(); // 위치를 옮긴 뒤 다른 화면이라면 그 화면 기준으로 다시
        }

        if (layout.Visible)
        {
            if (!window.IsVisible)
                window.Show();
        }
        else
        {
            window.Hide();
        }

        // 항상 클릭 통과. 편집 모드에서만 위젯을 잡고 끌 수 있게 끈다.
        var clickThrough = !_vm.IsEditMode;
        host.ClickThrough = clickThrough;
        _logger.LogInformation("Click-through requested={Requested}", clickThrough);
    }

    /// <summary>창을 놓는다. 편집 모드에서 창이 이 위치 변경을 사용자의 이동으로 알려도 저장하지 않는다.</summary>
    private void Place(InfoWidgetWindow window, PixelPoint position)
    {
        _placing = true;
        try
        {
            window.Position = position;
        }
        finally
        {
            _placing = false;
        }
    }

    /// <summary>
    /// 해상도가 달라도 화면에서 같은 비율로 보이도록 창 크기를 맞춘다
    /// (기준: 2880×1800 화면에서 보이는 비율, <see cref="WidgetSizing"/>).
    /// 창이 있는 화면을 쓰고, 모르면(또는 첫 실행이면) 주 화면.
    /// </summary>
    private void FitToScreen(bool primary = false)
    {
        if (_window is not { } window)
            return;
        var screen = primary ? null : window.Screens.ScreenFromWindow(window);
        var area = screen is not null ? ScreenAreas.FromScreen(screen) : WidgetPlacement.Primary(ScreenAreas.From(window.Screens));
        var (width, height) = (area.Bounds.Width, area.Bounds.Height);
        _vm.FitToScreen(width, height, area.Scale);
        window.Width = _vm.WindowWidth;
        window.Height = _vm.WindowHeight;
        if (_fitted != (width, height, area.Scale))
        {
            _logger.LogInformation("Widget fitted to {W}x{H} @ {Scale:P0}: {WW:F0}x{WH:F0} DIP, content x{CS:F2}",
                width, height, area.Scale, _vm.WindowWidth, _vm.WindowHeight, _vm.ContentScale);
            _fitted = (width, height, area.Scale);
        }
    }

    /// <summary>해상도·배율 변경: 바로 맞추고, OS가 창 크기를 한 번 더 조정하므로 잠시 뒤 다시 맞춘다.</summary>
    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() => Safe(() => FitToScreen(), "refit"), DispatcherPriority.Background);
        DispatcherTimer.RunOnce(() => Safe(() => FitToScreen(), "refit"), RefitDelay, DispatcherPriority.Background);
    }

    private void CreateWindow()
    {
        var window = new InfoWidgetWindow(_vm);
        _host = new WidgetWindowHost(window, _platform, WindowOptions, _logger);
        window.ScalingChanged += OnDisplayChanged;
        window.Screens.Changed += OnDisplayChanged;
        window.MovedByUser += OnMovedByUser;
        window.Closing += OnWindowClosing;
        window.Closed += OnWindowClosed;
        _window = window;
    }

    /// <summary>
    /// 창을 떼어 낸다. 닫는 것은 부른 쪽이 한다.
    /// 연결(host)은 창이 닫힐 때 스스로 OS 상태를 지우고 끊으므로 여기서 Dispose하지 않는다.
    /// </summary>
    private void DetachWindow(InfoWidgetWindow window)
    {
        window.ScalingChanged -= OnDisplayChanged;
        window.Screens.Changed -= OnDisplayChanged;
        window.MovedByUser -= OnMovedByUser;
        window.Closing -= OnWindowClosing;
        window.Closed -= OnWindowClosed;
        if (ReferenceEquals(_window, window))
        {
            _window = null;
            _host = null;
        }
    }

    /// <summary>
    /// 편집 모드에서 옮겼다 (끄는 동안 여러 번): 레이아웃은 바로 고치고(WPF와 같은 DIP), 설정 파일은 멈춘 뒤 한 번 쓴다.
    /// 우리가 창을 놓는 중이면 무시한다.
    /// </summary>
    private void OnMovedByUser(object? sender, EventArgs e)
    {
        if (_placing || _window is not { } window)
            return;
        var (left, top) = WidgetPlacement.ToDips(window.Position.X, window.Position.Y, ScreenAreas.From(window.Screens));
        _settings.Current.Widget.Left = left;
        _settings.Current.Widget.Top = top;
        _moveSave.Schedule();
        FitToScreen(); // 다른 화면으로 옮겼을 수 있음
    }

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
        if (sender is InfoWidgetWindow window)
            DetachWindow(window);
        if (_disposed || _appShuttingDown)
            return;
        _logger.LogInformation("Widget window was closed; recreating (explorer restart?)");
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
            _logger.LogInformation("Desktop restarted; recreating the widget window");
            DetachWindow(old);
            old.Close();
            CreateWindow();
            ApplyToWindow();
        }, "recreate after desktop restart"));

    /// <summary>OS 강조색이 바뀌면 위젯 색도 따라간다 (레이아웃에 색을 정해 두지 않았을 때).</summary>
    private void OnAccentColorChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() => Safe(() =>
        {
            if (!_disposed)
                ApplyToWindow();
        }, "restyle after accent change"));

    /// <summary>이벤트에서 부르는 작업은 예외를 밖으로 내지 않는다 (로그만 남긴다).</summary>
    private void Safe(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Info widget {What} failed", what);
        }
    }

    private static int Px(double dip, double scale) => (int)Math.Round(dip * scale);

    private static Rgb SafeParse(string hex)
    {
        try
        {
            return Rgb.Parse(hex);
        }
        catch (FormatException)
        {
            return Rgb.Parse("#60A5FA");
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _moveSave.Flush(); // 아직 쓰지 않은 이동
        _theme.AccentColorChanged -= OnAccentColorChanged;
        _platform.DesktopRestarted -= OnDesktopRestarted;
        if (_window is { } window)
        {
            DetachWindow(window);
            window.Close();
        }
    }
}
