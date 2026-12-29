using Avalonia.Data;
using Avalonia.Markup.Xaml;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Localization;

/// <summary>
/// 리소스 문구를 표시한다. XAML: <c>Text="{l:T Presets.Title}"</c>.
/// <see cref="Localizer.Instance"/>의 인덱서에 바인딩하므로 언어가 바뀌면(<c>Item[]</c> 변경 알림) 다시 그려진다.
/// </summary>
public sealed class T(string key) : MarkupExtension
{
    public string Key { get; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        // 컴파일된 바인딩은 XAML 안에서만 만들 수 있어 리플렉션 바인딩을 쓴다. 대상이 Localizer 하나뿐이라 비용이 작다.
        new ReflectionBinding($"[{Key}]")
        {
            Source = Localizer.Instance,
            Mode = BindingMode.OneWay,
        };
}
