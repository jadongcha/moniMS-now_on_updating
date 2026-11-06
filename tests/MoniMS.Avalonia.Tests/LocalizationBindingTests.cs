using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless.XUnit;
using MoniMS.Avalonia.Localization;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

public class LocalizationBindingTests
{
    [AvaloniaFact]
    public void T_shows_the_current_language()
    {
        var text = Bound("Common.Yes");

        Assert.Equal("Yes", text.Text);
    }

    [AvaloniaFact]
    public void T_updates_when_the_language_changes()
    {
        var text = Bound("Common.Yes");
        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal("예", text.Text);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void T_works_in_compiled_xaml()
    {
        // ManagerWindow의 Title="{l:T Manager.Title}"이 컴파일된 XAML에서도 바뀌는지
        var window = new ManagerWindow();
        try
        {
            Assert.Equal("MoniMS Settings", window.Title);
            Localizer.Instance.Apply(AppLanguage.Korean);
            Assert.Equal("MoniMS 설정", window.Title);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    /// <summary>XAML의 {l:T 키}와 같은 일을 코드로 한다.</summary>
    private static TextBlock Bound(string key)
    {
        var text = new TextBlock();
        text.Bind(TextBlock.TextProperty, (BindingBase)new T(key).ProvideValue(null!));
        return text;
    }
}
