using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MoniMS.App.Services;
using Velopack;
#if WINDOWS
using MoniMS.Platform.Windows.Settings;
#endif

namespace MoniMS.App;

public static class Program
{
    /// <summary>앱 기본 글꼴. WPF 앱과 같은 JetBrains Mono를 내장해서 쓴다.</summary>
    public const string MonoFont = "avares://MoniMS/Assets/Fonts#JetBrains Mono";

    [STAThread]
    public static void Main(string[] args)
    {
        // 설치/업데이트/제거 중에 Velopack이 앱을 특별한 인자로 실행하므로, 무엇보다 먼저 처리해야 한다.
#if WINDOWS
        VelopackApp.Build()
            // 제거 직전: "Windows 시작 시 실행" 등록을 지운다 (설정 폴더 %APPDATA%\MoniMS는 남겨 둔다)
            .OnBeforeUninstallFastCallback(_ => new StartupRegistration().Set(false, ""))
            .Run();
#else
        VelopackApp.Build().Run();
#endif

        // 진단: 앱을 띄우지 않고(단일 실행 확인도 하지 않고) 값만 출력하고 끝낸다. 실행 중인 MoniMS는 그대로 둔다
        if (DiagnoseCommand.IsRequested(args))
        {
            Environment.ExitCode = DiagnoseCommand.Run();
            return;
        }

        // 위젯 창이 늘 떠 있으므로 마지막 창이 닫힐 때가 아니라 직접 끝낸다 (App의 AppExit: 트레이 Exit, 리눅스는 설정 창 닫기)
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>Avalonia 설정. 디자이너도 이 이름의 메서드를 찾는다.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if WINDOWS
            // 위젯과 같은 방식: GPU 드라이버를 올리지 않는 소프트웨어 렌더링
            .With(new Win32PlatformOptions
            {
                RenderingMode = [Win32RenderingMode.Software],
                CompositionMode = [Win32CompositionMode.RedirectionSurface],
            })
#else
            .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
#endif
            .With(FontOptions())
            .LogToTrace();

    /// <summary>
    /// 기본 글꼴과 대체 글꼴. JetBrains Mono에는 한글이 없어서 Windows는 맑은 고딕으로 넘어가게 한다.
    /// 리눅스는 시스템 글꼴 설정(fontconfig)에 맡긴다.
    /// </summary>
    public static FontManagerOptions FontOptions() => new()
    {
        DefaultFamilyName = MonoFont,
        FontFallbacks = OperatingSystem.IsWindows()
            ? [new FontFallback { FontFamily = new FontFamily("Malgun Gothic") }]
            : [],
    };
}
