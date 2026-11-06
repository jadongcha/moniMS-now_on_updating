using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Logging;
using MoniMS.Avalonia.Services;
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
        // PresetService는 위젯 컨트롤러(IWidgetLayoutHost 등)가 필요해서 컨트롤러와 함께 등록한다

        // App
        services.AddSingleton<WindowService>();
        services.AddTransient<ManagerWindow>();
        return services;
    }
}
