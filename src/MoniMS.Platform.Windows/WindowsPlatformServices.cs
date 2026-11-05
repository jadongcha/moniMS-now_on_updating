using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core;

namespace MoniMS.Platform.Windows;

public static class WindowsPlatformServices
{
    /// <summary>Core 인터페이스의 Windows 구현을 등록한다.</summary>
    public static IServiceCollection AddWindowsPlatform(this IServiceCollection services)
    {
        services.AddSingleton<IPlatformCapabilities, WindowsPlatformCapabilities>();
        return services;
    }
}
