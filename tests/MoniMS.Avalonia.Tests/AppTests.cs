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
using MoniMS.Core.Tray;
#if WINDOWS
using MoniMS.Platform.Windows.Tray;
#endif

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
        Assert.Contains(services, d => d.ServiceType == typeof(TrayService));
        Assert.Contains(services, d => d.ServiceType == typeof(INotifier));
        Assert.Contains(services, d => d.ServiceType == typeof(UpdateChecker));
        Assert.Contains(services, d => d.ServiceType == typeof(AppExit));
        Assert.Contains(services, d => d.ServiceType == typeof(ITrayIcon));
    }

    [AvaloniaFact]
    public void Manager_view_model_is_built_from_the_registered_services()
    {
        // 앱 등록을 그대로 쓰되, 파일·OS를 건드리는 서비스만 임시 폴더와 가짜로 바꾼다
        var dir = Path.Combine(Path.GetTempPath(), "moniMS-di-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var media = new FakeMedia();
        var services = TestAppServices(dir);
        services.AddSingleton<IMediaSessionSource>(media);
        using var provider = services.BuildServiceProvider();
        try
        {
            var vm = WindowService.CreateManagerViewModel(provider, 2560, () => new PreviewScreen(0, 0, 0));

            Assert.Equal(2560, vm.Image.MaxWidth);
            Assert.False(vm.ShowWallpaperOption);
            Assert.Equal(1, media.Acquired);
            vm.Detach();
            Assert.Equal(1, media.Released);

            // 트레이와 종료 흐름도 풀린다. Show는 부르지 않는다 (아이콘을 화면에 넣지 않는다).
            // Windows 아이콘은 숨긴 창만 만들고, 공급자를 정리할 때 지운다.
#if WINDOWS
            Assert.IsType<WindowsTrayIcon>(provider.GetRequiredService<ITrayIcon>());
#else
            Assert.IsType<AvaloniaTrayIcon>(provider.GetRequiredService<ITrayIcon>());
#endif
            Assert.IsType<TrayNotifier>(provider.GetRequiredService<INotifier>());
            Assert.NotNull(provider.GetRequiredService<TrayService>());
            Assert.NotNull(provider.GetRequiredService<UpdateChecker>());
            Assert.Same(provider.GetRequiredService<AppExit>(), provider.GetRequiredService<AppExit>());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public void Update_restart_removes_the_tray_icon_first()
    {
        // Velopack 재시작은 Avalonia Exit 없이 프로세스를 끝내므로 등록된 정리가 트레이 아이콘을 지워야 한다
        var dir = Path.Combine(Path.GetTempPath(), "moniMS-di-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var tray = new FakeTrayIcon();
        var services = TestAppServices(dir);
        services.AddSingleton<IMediaSessionSource>(new FakeMedia());
        services.AddSingleton<ITrayIcon>(tray);
        using var provider = services.BuildServiceProvider();
        try
        {
            provider.GetRequiredService<TrayService>().Show();

            provider.GetRequiredService<UpdateService>().RunBeforeRestart();

            Assert.Equal(1, tray.Disposes);
            Assert.Null(tray.MenuProvider);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>앱 등록을 그대로 쓰되, 파일·OS를 건드리는 서비스만 임시 폴더와 가짜로 바꾼다.</summary>
    private static ServiceCollection TestAppServices(string dir)
    {
        var services = new ServiceCollection();
        services.AddMoniMSApp();
        services.RemoveAll<ILoggerProvider>(); // 실제 데이터 폴더에 로그 파일을 만들지 않는다
        services.AddSingleton<ISettingsStore>(new SettingsStore(Path.Combine(dir, "settings.json")));
        services.AddSingleton<IPresetStore>(new MemoryPresetStore(Path.Combine(dir, "presets")));
        services.AddSingleton(new ImageStore(Path.Combine(dir, "images")));
        services.AddSingleton<IWallpaperService>(new FakeWallpaper());
        services.AddSingleton<IThemeService>(new FakeTheme());
        services.AddSingleton<IDesktopIconService>(new FakeIcons());
        services.AddSingleton<IStartupRegistration>(new FakeStartup());
        services.AddSingleton<IPlatformCapabilities>(new FakeCapabilities(all: false));
        services.AddSingleton<IDialogService>(new FakeDialogs());
        return services;
    }

    [AvaloniaFact]
    public void App_icon_is_read_from_the_resources()
    {
        var bytes = AppIcon.ReadBytes();

        // .ico 머리: 예약 0, 형식 1(아이콘)
        Assert.Equal(new byte[] { 0, 0, 1, 0 }, bytes[..4]);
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
