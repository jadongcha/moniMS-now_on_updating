using System.Globalization;
using Avalonia.Headless;
using Avalonia.Threading;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

/// <summary>
/// 테스트에서 언어를 바꾼다. 언어를 바꾸면 {l:T} 바인딩이 걸린 컨트롤이 모두 다시 그려지는데,
/// 앞 테스트가 만든 창이 아직 수거되지 않았으면 그 컨트롤도 포함된다. 그래서 [Fact](UI 스레드가 아님)에서
/// 바로 바꾸면 "다른 스레드가 가진 개체" 예외가 가끔 난다 (리눅스에서 GC 시점에 따라 13개가 한꺼번에 실패했다).
/// 늘 headless UI 스레드에서 바꾸면 이 문제가 없다.
/// </summary>
internal static class TestLanguage
{
    public static void Apply(AppLanguage language, CultureInfo? systemCulture = null)
    {
        // 세션을 먼저 띄워야 Dispatcher.UIThread가 headless 스레드에 묶인다
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TestLanguage).Assembly);
        if (Dispatcher.UIThread.CheckAccess())
            Localizer.Instance.Apply(language, systemCulture);
        else
            session.Dispatch(() => Localizer.Instance.Apply(language, systemCulture), CancellationToken.None)
                .GetAwaiter().GetResult();
    }
}
