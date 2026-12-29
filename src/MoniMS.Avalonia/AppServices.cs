using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Logging;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;
using MoniMS.Core.Tray;
#if WINDOWS
using MoniMS.Platform.Windows;
using MoniMS.Platform.Windows.Tray;
#else
using MoniMS.Platform.Linux;
#endif

namespace MoniMS.Avalonia;

public static class AppServices
{
    /// <summary>앱이 쓰는 서비스를 등록한다. OS별 구현은 빌드 대상에 따라 고른다.</summary>
    public static IServiceCollection AddMoniMSApp(this IServiceCollection services)
    {
        services.AddLogging(b =>
        {
            b.AddDebug();
            // 공장 함수로 등록해서 서비스를 실제로 만들 때만 로그 폴더를 만든다
            b.Services.AddSingleton<ILoggerProvider>(_ =>
                new FileLoggerProvider(Path.Combine(AppPaths.DataDirectory, "logs")));
        });

        // OS별 구현
#if WINDOWS
        services.AddWindowsPlatform();
        // Avalonia 트레이에는 알림 풍선과 더블클릭이 없어서 Win32로 직접 만든다.
        // 숨긴 창을 만들므로 UI 스레드에서 처음 꺼낸다 (App.Start). 공급자를 정리할 때 아이콘도 지운다.
        services.AddSingleton<ITrayIcon>(sp =>
            new WindowsTrayIcon(AppIcon.ReadBytes(), "MoniMS", sp.GetRequiredService<ILogger<WindowsTrayIcon>>()));
#else
        services.AddLinuxPlatform();
        services.AddSingleton<ITrayIcon, AvaloniaTrayIcon>();
#endif

        // Core
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IPresetStore>(sp => new PresetStore(logger: sp.GetRequiredService<ILogger<PresetStore>>()));
        services.AddSingleton<ISystemMonitor, SystemMonitor>();
        services.AddSingleton<PresetService>();

        // 위젯 컨트롤러: 자기 자신과 Core의 호스트 인터페이스로 같은 인스턴스를 낸다.
        // 정보·사진·음악·파일 위젯은 창을 가진다 (IThemeService, IWidgetWindowPlatform은 OS별 등록).
        // 창을 가진 컨트롤러는 IDisposable이라 앱이 끝날 때 서비스 공급자가 정리한다.
        services.AddSingleton<InfoWidgetViewModel>();
        services.AddSingleton<InfoWidgetController>();
        services.AddSingleton<IWidgetLayoutHost>(sp => sp.GetRequiredService<InfoWidgetController>());
        services.AddSingleton<ImageStore>(_ => new ImageStore());
        services.AddSingleton<ImageLoader>(); // 대체 디코더(IFallbackImageDecoder)는 OS별 등록
        services.AddSingleton<ImageWidgetController>();
        services.AddSingleton<IImageWidgetHost>(sp => sp.GetRequiredService<ImageWidgetController>());
        services.AddSingleton<FileWidgetController>();
        services.AddSingleton<IFileWidgetHost>(sp => sp.GetRequiredService<FileWidgetController>());
        services.AddSingleton<FileIconCache>();
        services.AddSingleton<FileWidgetViewModel>();
        services.AddSingleton<MediaWidgetViewModel>();
        services.AddSingleton<MediaWidgetController>();
        services.AddSingleton<IMediaWidgetHost>(sp => sp.GetRequiredService<MediaWidgetController>());

        // App
        services.AddSingleton<AppExit>();
        services.AddSingleton<INotifier, TrayNotifier>();
        services.AddSingleton<PresetApplier>();
        // 업데이트 재시작은 Avalonia Exit 없이 프로세스를 끝내므로 트레이 아이콘을 먼저 지운다 (누를 때 꺼낸다).
        // TrayService.Dispose는 두 번 불러도 괜찮다. 재시작은 설정 창 명령(UI 스레드)에서 부른다.
        services.AddSingleton(sp => new UpdateService(sp.GetRequiredService<ILogger<UpdateService>>(),
            beforeRestart: () => sp.GetRequiredService<TrayService>().Dispose()));
        services.AddSingleton(sp =>
        {
            var updates = sp.GetRequiredService<UpdateService>();
            // 설치본일 때만 확인한다. 새 버전이 있으면 그 버전 문자열
            return new UpdateChecker(
                async _ => updates.IsSupported ? (await updates.CheckAsync())?.TargetFullRelease.Version.ToString() : null,
                sp.GetRequiredService<INotifier>(), sp.GetRequiredService<ILogger<UpdateChecker>>());
        });
        services.AddSingleton(sp => TrayWidgets.From(sp.GetRequiredService<InfoWidgetController>(),
            sp.GetRequiredService<ImageWidgetController>(), sp.GetRequiredService<FileWidgetController>(),
            sp.GetRequiredService<MediaWidgetController>()));
        services.AddSingleton(sp => new TrayMenuBuilder(
            sp.GetRequiredService<PresetService>(), sp.GetRequiredService<PresetApplier>(),
            sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<TrayWidgets>(),
            sp.GetRequiredService<IPlatformCapabilities>(), sp.GetRequiredService<INotifier>(),
            // 메뉴를 누를 때 꺼낸다 (설정 창 서비스와 종료 요청은 만들 때 필요 없다)
            showSettings: () => sp.GetRequiredService<WindowService>().ShowManager(),
            exit: sp.GetRequiredService<AppExit>().Request,
            sp.GetRequiredService<ILogger<TrayMenuBuilder>>()));
        services.AddSingleton<TrayService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<UiErrorReporter>();
        services.AddSingleton<WindowService>();
        services.AddTransient<ManagerWindow>();
        return services;
    }
}
