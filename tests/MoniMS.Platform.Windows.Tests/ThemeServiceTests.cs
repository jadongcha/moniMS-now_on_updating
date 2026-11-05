using MoniMS.Core.Presets;
using MoniMS.Platform.Windows.Desktop;

namespace MoniMS.Platform.Windows.Tests;

public class ThemeServiceTests
{
    [Fact]
    public void Theme_apply_is_skipped_only_when_nothing_would_change()
    {
        var current = new ThemeSettings { AppsUseLightTheme = true, SystemUsesLightTheme = true, AccentColor = "#0078D4" };
        Assert.True(ThemeService.IsCurrent(current, new ThemeSettings { AppsUseLightTheme = true, SystemUsesLightTheme = true, AccentColor = "#0078d4" }));
        // 라이트 모드에선 작업표시줄 강조색이 꺼진 채로 저장되므로 같은 상태
        Assert.True(ThemeService.IsCurrent(current, new ThemeSettings
        {
            AppsUseLightTheme = true, SystemUsesLightTheme = true, AccentOnStartAndTaskbar = true, AccentColor = "#0078D4",
        }));
        Assert.False(ThemeService.IsCurrent(current, new ThemeSettings { AppsUseLightTheme = false, SystemUsesLightTheme = true, AccentColor = "#0078D4" }));
        Assert.False(ThemeService.IsCurrent(current, new ThemeSettings { AppsUseLightTheme = true, SystemUsesLightTheme = true, AccentColor = "#FF0000" }));
    }
}
