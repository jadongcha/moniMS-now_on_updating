using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux;

public static class LinuxPlatformServices
{
    /// <summary>
    /// Core 인터페이스의 리눅스 구현을 등록한다. 지금은 시스템 정보만 있고, 바탕화면·음악 등은 Phase 5·6에서 더한다.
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
        return services;
    }
}
