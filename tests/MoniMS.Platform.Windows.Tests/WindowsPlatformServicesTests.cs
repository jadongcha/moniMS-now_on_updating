using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Media;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Windows.Tests;

public class WindowsPlatformServicesTests
{
    private static ServiceProvider Build() =>
        new ServiceCollection().AddLogging().AddWindowsPlatform().BuildServiceProvider();

    [Fact]
    public void Windows_supports_every_capability()
    {
        var c = Build().GetRequiredService<IPlatformCapabilities>();
        Assert.True(c.SupportsDesktopIcons);
        Assert.True(c.SupportsPerAppVolume);
        Assert.True(c.SupportsWallpaper);
        Assert.True(c.SupportsThemeColors);
        Assert.True(c.SupportsMediaSessions);
        Assert.True(c.SupportsStartupRegistration);
        Assert.True(c.SupportsFileActions);
    }

    /// <summary>등록이 빠지면 앱 시작 때에야 터지므로 여기서 미리 잡는다.</summary>
    [Theory]
    [InlineData(typeof(IPlatformCapabilities))]
    [InlineData(typeof(ICpuUsageSource))]
    [InlineData(typeof(IGpuUsageSource))]
    [InlineData(typeof(IMemoryInfoSource))]
    [InlineData(typeof(IStaticInfoSource))]
    [InlineData(typeof(ISensorSource))]
    [InlineData(typeof(IDiskSource))]
    [InlineData(typeof(IWallpaperService))]
    [InlineData(typeof(IThemeService))]
    [InlineData(typeof(IDesktopIconService))]
    [InlineData(typeof(IMediaSessionSource))]
    [InlineData(typeof(IAudioVolumeControl))]
    [InlineData(typeof(IStartupRegistration))]
    [InlineData(typeof(IFileNameComparer))]
    [InlineData(typeof(IWidgetWindowPlatform))]
    [InlineData(typeof(IFallbackImageDecoder))]
    public void Every_platform_service_is_registered(Type service)
    {
        using var provider = Build();
        Assert.NotNull(provider.GetRequiredService(service));
    }
}
