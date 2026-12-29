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
        Assert.False(c.SupportsFileActions);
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

    [Fact]
    public void Linux_has_no_file_actions()
    {
        using var root = new FakeRoot();
        using var provider = Build(root);
        Assert.False(provider.GetRequiredService<IPlatformCapabilities>().SupportsFileActions);
    }

    [Fact]
    public async Task Null_file_shell_reports_defaults_and_does_nothing()
    {
        using var root = new FakeRoot();
        using var provider = Build(root);
        var shell = provider.GetRequiredService<IFileShell>();
        Assert.Equal(new FileViewSettings(false, false, true), shell.GetViewSettings());
        Assert.False(await shell.TransferAsync(["a"], "b", TransferAction.Copy, 0));
        Assert.False(await shell.DeleteAsync(["a"], false, 0));
        Assert.False(shell.ClipboardHasFiles());
        Assert.Empty(shell.GetClipboard().Paths);
        shell.SetClipboard(["a"], false);
        shell.ClearClipboardIfStill(["a"]);
        shell.CopyPaths(["a"]);
        shell.ShowItemsMenu(0, ["a"], 0, 0, false, null);
        shell.ShowFolderMenu(0, "a", 0, 0, false);
        shell.ShowProperties(0, ["a"]);
        await shell.OpenAsync("a", 0);
        await shell.OpenWithAsync("a", 0);
        await shell.OpenFolderAsync("a");
        await shell.RevealAsync("a");
        Assert.Throws<PlatformNotSupportedException>(() => shell.Rename("a", "b"));
    }

    [Fact]
    public async Task Null_icon_source_has_no_icons_and_uses_the_folder_name()
    {
        using var root = new FakeRoot();
        using var provider = Build(root);
        var icons = provider.GetRequiredService<IFileIconSource>();
        var path = Path.Combine(Path.GetTempPath(), "Work");
        var request = icons.CreateRequest(path, true, FileAttributes.Directory);
        Assert.Null(await icons.LoadAsync(request));
        Assert.Equal("Work", await icons.GetDisplayNameAsync(path));
    }
}
