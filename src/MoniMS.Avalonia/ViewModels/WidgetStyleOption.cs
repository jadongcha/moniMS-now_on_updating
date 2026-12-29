using CommunityToolkit.Mvvm.ComponentModel;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.ViewModels;

/// <summary>
/// 위젯 스타일 콤보 상자의 항목: 저장되는 값(<see cref="WidgetStyle"/>)과 현재 언어의 표시 이름.
/// 항목 객체는 세 탭이 함께 쓰고 한 번만 만든다. 언어가 바뀌면 표시 이름만 바뀌므로 콤보 상자의 선택이 풀리지 않는다.
/// </summary>
public sealed class WidgetStyleOption : ObservableObject
{
    private WidgetStyleOption(WidgetStyle value)
    {
        Value = value;
    }

    /// <summary>설정·프리셋에 저장되는 값.</summary>
    public WidgetStyle Value { get; }

    public string DisplayName => Localizer.Instance["WidgetStyle." + Value];

    /// <summary>모든 스타일 (열거형 순서).</summary>
    public static IReadOnlyList<WidgetStyleOption> All { get; } = Create();

    private static WidgetStyleOption[] Create()
    {
        var options = Enum.GetValues<WidgetStyle>().Select(v => new WidgetStyleOption(v)).ToArray();
        // 정적 구독이라 해제하지 않는다 (객체가 앱 수명 내내 하나뿐)
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            foreach (var option in options)
                option.OnPropertyChanged(nameof(DisplayName));
        };
        return options;
    }
}
