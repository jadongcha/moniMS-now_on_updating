using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Media;
using MoniMS.Core.Settings;

namespace MoniMS.Platform.Linux.Tests;

public class NullServicesTests
{
    private static ServiceProvider Build(FakeRoot root) =>
        new ServiceCollection().AddLinuxPlatform(root.Root).BuildServiceProvider();

    [Theory]
    [InlineData(typeof(IPlatformCapabilities))]
    [InlineData(typeof(IWallpaperService))]
    [InlineData(typeof(IThemeService))]
    [InlineData(typeof(IDesktopIconService))]
    [InlineData(typeof(IMediaSessionSource))]
    [InlineData(typeof(IAudioVolumeControl))]
    [InlineData(typeof(IStartupRegistration))]
    [InlineData(typeof(IWidgetWindowPlatform))]
    [InlineData(typeof(IFileNameComparer))]
    [InlineData(typeof(IFallbackImageDecoder))]
    public void Every_placeholder_service_is_registered(Type service)
    {
        using var root = new FakeRoot();
        using var provider = Build(root);
        Assert.NotNull(provider.GetRequiredService(service));
    }

    [Fact]
    public void Linux_capabilities_are_all_off_for_now()
    {
        using var root = new FakeRoot();
        using var provider = Build(root);
        var c = provider.GetRequiredService<IPlatformCapabilities>();
        Assert.False(c.SupportsDesktopIcons);
        Assert.False(c.SupportsPerAppVolume);
        Assert.False(c.SupportsWallpaper);
        Assert.False(c.SupportsThemeColors);
        Assert.False(c.SupportsMediaSessions);
        Assert.False(c.SupportsStartupRegistration);
    }

    [Fact]
    public async Task Null_services_do_not_throw()
    {
        using var root = new FakeRoot();
        using var s = Build(root);

        var theme = s.GetRequiredService<IThemeService>();
        Assert.Equal(new Rgb(0x60, 0xA5, 0xFA), theme.GetAccentColor());
        Assert.NotNull(theme.Capture());
        theme.Apply(new());
        EventHandler onAccent = (_, _) => { };
        theme.AccentColorChanged += onAccent;
        theme.AccentColorChanged -= onAccent;

        var wallpaper = s.GetRequiredService<IWallpaperService>();
        Assert.Empty(wallpaper.Capture("x").Monitors);
        wallpaper.Apply(new(), "x");

        var icons = s.GetRequiredService<IDesktopIconService>();
        Assert.Empty(icons.Capture().Icons);
        Assert.Equal(new IconApplyResult(0, 0, false), icons.Apply(new()));

        var startup = s.GetRequiredService<IStartupRegistration>();
        startup.Set(true, "x");
        Assert.False(startup.IsEnabled);

        var media = s.GetRequiredService<IMediaSessionSource>();
        media.Acquire();
        Assert.False(media.IsAvailable);
        Assert.Empty(media.Sessions);
        Assert.Null(media.Current);
        await media.PlayPauseAsync();
        await media.NextAsync();
        await media.PreviousAsync();
        await media.SeekAsync(TimeSpan.Zero);
        media.ShowNextSession();
        media.Release();

        var volume = s.GetRequiredService<IAudioVolumeControl>();
        Assert.Null(volume.GetSystem());
        Assert.Null(volume.GetApp(["a"]));
        Assert.False(volume.SetSystem(0.5f));
        Assert.False(volume.SetSystemMute(true));
        Assert.False(volume.SetApp(["a"], 0.5f));
        Assert.False(volume.SetAppMute(["a"], true));

        var window = s.GetRequiredService<IWidgetWindowPlatform>();
        window.Apply(1, new WidgetWindowOptions(false));
        window.SetClickThrough(1, true);
        Assert.Null(window.ProcessMessage(1, 0, 0, 0));
        Assert.False(window.IsOccluded(1));
        window.Forget(1);
        EventHandler<bool> onLock = (_, _) => { };
        window.SessionLockChanged += onLock;
        window.SessionLockChanged -= onLock;

        Assert.Null(s.GetRequiredService<IFallbackImageDecoder>().Decode([1, 2, 3], 100));
    }
}
