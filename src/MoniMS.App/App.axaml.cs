using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoniMS.App.Services;
using MoniMS.Core.Localization;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.App;

public partial class App : Application
{
    private ISingleInstance? _instance;
    private ServiceProvider? _services;
    private TrayService? _tray;
    private ILogger<App>? _logger;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // 데스크톱으로 실행했을 때만 시작한다. 화면 없는 테스트(수명 없음)에서는 리소스만 쓴다.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // 중복 실행 방지. Windows는 같은 빌드면 기존 설정 창을 띄우고, 예전 빌드면 넘겨받는다.
        _instance = SingleInstance.Create();
        if (!_instance.TryAcquire())
        {
            _instance.Dispose();
            _instance = null;
            // 아직 메인 루프가 돌기 전이라 바로 끝내면 루프가 그대로 시작된다. 루프가 돌면 끝낸다.
            Dispatcher.UIThread.Post(() => desktop.Shutdown());
            return;
        }

        _services = new ServiceCollection().AddMoniMSApp().BuildServiceProvider();
        _logger = _services.GetRequiredService<ILogger<App>>();
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            // 화면 오류 하나로 앱이 끝나지 않게 한다 (WPF 앱과 같음). 로그와 오류 창은 UiErrorReporter가 맡는다
            _services?.GetRequiredService<UiErrorReporter>().Report(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            _logger?.LogCritical(e.ExceptionObject as Exception, "Unhandled exception");
        // 앱이 끝날 때 백그라운드 작업(업데이트 확인)을 멈춘다
        var stopping = new CancellationTokenSource();
        desktop.Exit += (_, _) => Stop(stopping);

        var settings = _services.GetRequiredService<ISettingsStore>().Current;
        Localizer.Instance.Apply(Localizer.Parse(settings.Language));
        AppTheme.Apply(settings.UiTheme);

        // 정보 위젯 갱신 주기 (WPF App.OnStartup과 같음)
        var monitor = _services.GetRequiredService<ISystemMonitor>();
        monitor.Interval = TimeSpan.FromMilliseconds(Math.Clamp(settings.RefreshIntervalMs, 250, 10000));
        monitor.Start();

        _services.GetRequiredService<InfoWidgetController>().Initialize();
        _services.GetRequiredService<ImageWidgetController>().Initialize();
        _services.GetRequiredService<MediaWidgetController>().Initialize();
        _services.GetRequiredService<FileWidgetController>().Initialize();

        // 트레이 아이콘. Windows 아이콘은 숨긴 창을 만들므로 여기(UI 스레드)에서 처음 꺼낸다.
        _tray = _services.GetRequiredService<TrayService>();
        _tray.Show();

        // 종료 요청은 AppExit 하나로 모은다 (트레이 Exit, 다른 실행의 종료 요청, 리눅스의 설정 창 닫기).
        // 여러 번 불려도 Shutdown은 한 번만 부른다.
        var exit = _services.GetRequiredService<AppExit>();
        exit.Requested += (_, _) => desktop.Shutdown();

        var windows = _services.GetRequiredService<WindowService>();
        _instance.ActivateRequested += (_, _) => Dispatcher.UIThread.Post(windows.ShowManager);
        _instance.ExitRequested += (_, _) => Dispatcher.UIThread.Post(exit.Request);
        // Windows는 설정 창을 닫아도 트레이에 남는다 (트레이 더블클릭, 메뉴, 다시 실행으로 다시 띄운다).
        // 리눅스는 트레이가 없을 수 있고 두 번째 실행으로 설정 창을 띄우지 못해서 설정 창을 닫으면 끝낸다.
        if (!OperatingSystem.IsWindows())
            windows.ManagerClosed += (_, _) => exit.Request();

        // 업데이트 확인은 기다리지 않는다. 예외는 UpdateChecker 안에서 로그로 끝나고, 앱이 끝나면 조용히 멈춘다.
        _ = _services.GetRequiredService<UpdateChecker>().RunAsync(stopping.Token);

        _logger.LogInformation("MoniMS started");
        // --background(Windows 시작 시 실행)면 위젯만 띄운다. 다시 실행하면 설정 창이 뜬다.
        if (desktop.Args?.Contains("--background") != true)
            windows.ShowManager();
    }

    /// <summary>종료 정리를 이미 했는지. Exit가 두 번 와도(리눅스) 한 번만 정리한다.</summary>
    private bool _stopped;

    /// <summary>앱이 끝날 때 한 번만 정리한다 (테스트용 internal).</summary>
    internal void Stop(CancellationTokenSource stopping)
    {
        if (_stopped)
            return;
        _stopped = true;
        _logger?.LogInformation("MoniMS stopped");
        // 백그라운드 작업을 멈추고, 아이콘이 트레이에 남지 않도록 서비스보다 먼저 지운다
        stopping.Cancel();
        _tray?.Dispose();
        _tray = null;
        _services?.Dispose();
        _services = null;
        stopping.Dispose();
        _instance?.Dispose();
        _instance = null;
    }
}
