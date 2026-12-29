using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Media;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Windows.Desktop;
using MoniMS.Platform.Windows.Files;
using MoniMS.Platform.Windows.Imaging;
using MoniMS.Platform.Windows.Media;
using MoniMS.Platform.Windows.Settings;
using MoniMS.Platform.Windows.SystemInfo;

namespace MoniMS.Platform.Windows;

public static class WindowsPlatformServices
{
    /// <summary>Core 인터페이스의 Windows 구현을 등록한다.</summary>
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IPlatformCapabilities, WindowsPlatformCapabilities>();

        // 시스템 정보
        services.AddSingleton<ICpuUsageSource, CpuUsageProvider>();
        services.AddSingleton<IGpuUsageSource, GpuUsageProvider>();
        services.AddSingleton<IMemoryInfoSource, WindowsMemoryInfoSource>();
        services.AddSingleton<IStaticInfoSource, StaticInfoReader>();
        services.AddSingleton<IDiskSource, WindowsDiskSource>();
        services.AddSingleton<ISensorSource, NullSensorSource>(); // 온도·팬은 Phase 8

        // 바탕화면
        services.AddSingleton<IWallpaperService, WallpaperService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IDesktopIconService, DesktopIconService>();

        // 음악
        services.AddSingleton<IMediaSessionSource, MediaSessions>();
        services.AddSingleton<IAudioVolumeControl, AudioVolume>();

        services.AddSingleton<IStartupRegistration, StartupRegistration>();
        services.AddSingleton<IFileNameComparer, ShellNameComparer>();
        services.AddSingleton<IFileShell, WindowsFileShell>();
        services.AddSingleton<IFileIconSource, WindowsFileIconSource>();
        services.AddSingleton<IWidgetWindowPlatform, WindowsWidgetWindowPlatform>();

        // SkiaSharp가 못 읽는 형식(TIFF 등)은 WIC로
        services.AddSingleton<IFallbackImageDecoder, WicImageDecoder>();
        return services;
    }
}
