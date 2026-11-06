using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.Views;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

public class AppTests
{
    [Fact]
    public void AddMoniMSApp_registers_everything_the_window_needs()
    {
        // 만들지 않고 의존 관계만 확인한다 (실제 설정 파일을 읽지 않는다)
        var services = new ServiceCollection().AddMoniMSApp();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        Assert.Contains(services, d => d.ServiceType == typeof(WindowService));
        Assert.Contains(services, d => d.ServiceType == typeof(ManagerWindow));
    }

    [AvaloniaFact]
    public void Manager_view_model_is_built_from_the_registered_services()
    {
        // 앱 등록을 그대로 쓰되, 파일·OS를 건드리는 서비스만 임시 폴더와 가짜로 바꾼다
        var dir = Path.Combine(Path.GetTempPath(), "moniMS-di-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var media = new FakeMedia();
        var services = new ServiceCollection().AddMoniMSApp();
        services.RemoveAll<ILoggerProvider>(); // 실제 데이터 폴더에 로그 파일을 만들지 않는다
        services.AddSingleton<ISettingsStore>(new SettingsStore(Path.Combine(dir, "settings.json")));
        services.AddSingleton<IPresetStore>(new MemoryPresetStore(Path.Combine(dir, "presets")));
        services.AddSingleton(new ImageStore(Path.Combine(dir, "images")));
        services.AddSingleton<IWallpaperService>(new FakeWallpaper());
        services.AddSingleton<IThemeService>(new FakeTheme());
        services.AddSingleton<IDesktopIconService>(new FakeIcons());
        services.AddSingleton<IMediaSessionSource>(media);
        services.AddSingleton<IStartupRegistration>(new FakeStartup());
        services.AddSingleton<IPlatformCapabilities>(new FakeCapabilities(all: false));
        services.AddSingleton<IDialogService>(new FakeDialogs());
        using var provider = services.BuildServiceProvider();
        try
        {
            var vm = WindowService.CreateManagerViewModel(provider, 2560);

            Assert.Equal(2560, vm.Image.MaxWidth);
            Assert.False(vm.ShowWallpaperOption);
            Assert.Equal(1, media.Acquired);
            vm.Detach();
            Assert.Equal(1, media.Released);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Virtual_screen_width_falls_back_without_screens()
    {
        Assert.Equal(1920, ManagerWindow.VirtualScreenWidth(null));
        Assert.Equal(1280, ManagerWindow.VirtualScreenWidth(null, 1280));
    }

    [AvaloniaFact]
    public void Headless_tests_do_not_start_the_desktop_app()
    {
        // 데스크톱 수명이 있으면 App이 단일 실행 잠금을 잡아 설치된 MoniMS를 끈다
        Assert.IsNotAssignableFrom<IClassicDesktopStyleApplicationLifetime>(Application.Current!.ApplicationLifetime);
    }

    [AvaloniaFact]
    public void Default_font_is_the_bundled_JetBrains_Mono()
    {
        var typeface = new Typeface(FontFamily.Default);

        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs));
        Assert.Equal("JetBrains Mono", glyphs.FamilyName);
    }
}
