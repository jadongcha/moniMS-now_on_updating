using Avalonia;
using Avalonia.Styling;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>설정 창 밝게/어둡게를 앱 전체에 적용한다 (WPF의 UiThemeManager.Apply).</summary>
public static class AppTheme
{
    public static ThemeVariant ToVariant(UiTheme theme) => theme == UiTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

    /// <summary>앱이 아직 없으면(테스트 등) 아무것도 하지 않는다.</summary>
    public static void Apply(UiTheme theme)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = ToVariant(theme);
    }
}
