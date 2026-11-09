using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Localization;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Avalonia;

public partial class App : Application
{
    private ISingleInstance? _instance;
    private ServiceProvider? _services;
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
            // 화면 오류 하나로 앱이 끝나지 않게 한다 (WPF 앱과 같음)
            _logger?.LogError(e.Exception, "UI exception");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            _logger?.LogCritical(e.ExceptionObject as Exception, "Unhandled exception");
        desktop.Exit += (_, _) => Stop();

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

        var windows = _services.GetRequiredService<WindowService>();
        _instance.ActivateRequested += (_, _) => Dispatcher.UIThread.Post(windows.ShowManager);
        _instance.ExitRequested += (_, _) => Dispatcher.UIThread.Post(() => desktop.Shutdown());
        // 트레이가 생기기 전(세션 4)까지는 설정 창을 닫으면 앱이 끝난다
        windows.ManagerClosed += (_, _) => desktop.Shutdown();

        _logger.LogInformation("MoniMS started");
        // --background(Windows 시작 시 실행)면 위젯만 띄운다. 다시 실행하면 설정 창이 뜬다.
        if (desktop.Args?.Contains("--background") != true)
            windows.ShowManager();
    }

    private void Stop()
    {
        _logger?.LogInformation("MoniMS stopped");
        _services?.Dispose();
        _services = null;
        _instance?.Dispose();
        _instance = null;
    }
}
