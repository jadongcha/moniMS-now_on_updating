using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core;
using MoniMS.Core.SystemInfo;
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
        services.AddSingleton<ISensorSource, NullSensorSource>(); // 온도·팬은 Phase 8
        return services;
    }
}
