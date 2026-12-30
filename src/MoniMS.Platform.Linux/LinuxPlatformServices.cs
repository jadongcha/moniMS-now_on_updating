using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Media;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.Desktop;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux;

public static class LinuxPlatformServices
{
    /// <summary>
    /// Core 인터페이스의 리눅스 구현을 등록한다. 시스템 정보만 실제 구현이고,
    /// 바탕화면·음악·창 고정 등은 Phase 5·6에서 채울 때까지 빈 구현(NullServices)이다.
    /// </summary>
    /// <param name="root">/proc, /sys 등을 찾을 루트. 테스트에서 가짜 폴더를 넘긴다.</param>
    public static IServiceCollection AddLinuxPlatform(this IServiceCollection services, string root = "/")
    {
        services.AddSingleton<INvml, NvmlLibrary>();
        services.AddSingleton(sp => new NvmlGpuReader(root, sp.GetRequiredService<INvml>()));

        services.AddSingleton<ICpuUsageSource>(_ => new ProcCpuSource(root));
        services.AddSingleton<IGpuUsageSource>(sp => new LinuxGpuSource(root, sp.GetRequiredService<NvmlGpuReader>()));
        services.AddSingleton<IMemoryInfoSource>(_ => new ProcMemorySource(root));
        services.AddSingleton<IStaticInfoSource>(sp =>
            new LinuxStaticInfoSource(root, sp.GetRequiredService<IMemoryInfoSource>(), sp.GetRequiredService<NvmlGpuReader>()));
        services.AddSingleton<IDiskSource>(_ => new LinuxDiskSource(root));
        services.AddSingleton<ISensorSource>(sp => new LinuxSensorSource(root, sp.GetRequiredService<NvmlGpuReader>()));

        // 아직 만들지 않은 기능
        services.AddSingleton<IPlatformCapabilities, LinuxPlatformCapabilities>();
        services.AddSingleton<IWallpaperService, NullWallpaperService>();
        services.AddSingleton<IThemeService, NullThemeService>();
        services.AddSingleton<IDesktopIconService, NullDesktopIconService>();
        services.AddSingleton<IMediaSessionSource, NullMediaSessionSource>();
        services.AddSingleton<IAudioVolumeControl, NullAudioVolumeControl>();
        services.AddSingleton<IStartupRegistration, NullStartupRegistration>();
        services.AddSingleton<IWidgetWindowPlatform>(sp =>
            new X11WidgetWindowPlatform(sp.GetService<ILogger<X11WidgetWindowPlatform>>()));
        services.AddSingleton<IFileNameComparer, NaturalNameComparer>();
        services.AddSingleton<IFileShell, NullFileShell>();
        services.AddSingleton<IFileIconSource, NullFileIconSource>();

        // SkiaSharp가 못 읽는 형식(TIFF)은 리눅스에서 지원하지 않는다
        services.AddSingleton<IFallbackImageDecoder, NullImageDecoder>();
        return services;
    }
}
