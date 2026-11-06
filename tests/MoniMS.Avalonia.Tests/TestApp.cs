using Avalonia;
using Avalonia.Headless;
using MoniMS.Avalonia;
using MoniMS.Avalonia.Tests;

// 화면 없이 Avalonia를 띄운다. 앱의 App(리소스, 테마)을 그대로 쓰지만 데스크톱 수명이 없으므로
// 단일 실행 잠금, 설정 읽기, 창 띄우기는 하지 않는다 (설치된 MoniMS를 끄지 않는다).
[assembly: AvaloniaTestApplication(typeof(TestApp))]

// Localizer.Instance는 프로세스 전체가 같이 쓰고 테스트가 언어를 바꾸므로 동시에 돌리지 않는다.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MoniMS.Avalonia.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHarfBuzz()
            .With(Program.FontOptions())
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
