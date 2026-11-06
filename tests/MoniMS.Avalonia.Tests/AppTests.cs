using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.Views;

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
