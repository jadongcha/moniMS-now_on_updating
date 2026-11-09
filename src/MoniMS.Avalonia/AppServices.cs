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
#if WINDOWS
using MoniMS.Platform.Windows;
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
#else
        services.AddLinuxPlatform();
#endif

        // Core
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<IPresetStore>(sp => new PresetStore(logger: sp.GetRequiredService<ILogger<PresetStore>>()));
        services.AddSingleton<ISystemMonitor, SystemMonitor>();
        services.AddSingleton<PresetService>();

        // 위젯 컨트롤러: 자기 자신과 Core의 호스트 인터페이스로 같은 인스턴스를 낸다.
        // 정보·사진·음악 위젯은 창을 가진다 (IThemeService, IWidgetWindowPlatform은 OS별 등록). 파일 위젯 창은 세션 3에서 붙는다.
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
        services.AddSingleton<PresetApplier>();
        services.AddSingleton<UpdateService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<WindowService>();
        services.AddTransient<ManagerWindow>();
        return services;
    }
}
