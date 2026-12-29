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
        // [AvaloniaFact] 안이면 이미 headless UI 스레드다 (Avalonia 동기화 컨텍스트가 걸려 있다).
        // Dispatcher.UIThread.CheckAccess()로 묻지 않는다: 테스트마다 디스패처를 새로 만드는 격리 방식이라
        // UI 스레드가 아닌 곳에서 물으면 그 스레드에 새 디스패처가 생겨 true가 나온다.
        if (SynchronizationContext.Current is AvaloniaSynchronizationContext)
        {
            Localizer.Instance.Apply(language, systemCulture);
            return;
        }
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TestLanguage).Assembly)
            .Dispatch(() => Localizer.Instance.Apply(language, systemCulture), CancellationToken.None)
            .GetAwaiter().GetResult();
    }
}
