using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace MoniMS.Core.Localization;

/// <summary>
/// 표시 언어와 문구 조회. 리소스는 스레드의 CurrentUICulture가 아니라 여기서 정한 언어로 읽는다.
/// 앱이 <see cref="Apply"/>를 부르기 전에는 시스템이 한국어여도 영어다.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private static readonly ResourceManager Resources =
        new("MoniMS.Core.Localization.Strings", typeof(Localizer).Assembly);

    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko");

    /// <summary>앱 전체가 쓰는 인스턴스.</summary>
    public static Localizer Instance { get; } = new();

    public Localizer()
    {
    }

    /// <summary>마지막으로 적용한 설정 값 (System일 수 있음).</summary>
    public AppLanguage Language { get; private set; } = AppLanguage.English;

    /// <summary>실제로 문구를 읽는 언어. 영어(en) 또는 한국어(ko).</summary>
    public CultureInfo Culture { get; private set; } = English;

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? LanguageChanged;

    /// <summary>키의 문구. 현재 언어에 없으면 영어, 영어에도 없으면 키 자체.</summary>
    public string this[string key] =>
        Resources.GetString(key, Culture) ?? Resources.GetString(key, English) ?? key;

    /// <summary>문구의 {0} 자리에 값을 넣는다. 값 안의 중괄호는 해석하지 않는다.</summary>
    public string Format(string key, params object?[] args)
    {
        var template = this[key];
        try
        {
            return string.Format(Culture, template, args);
        }
        catch (FormatException)
        {
            return template; // 번역 실수(자리 수 불일치, 깨진 중괄호)로 앱이 죽지 않게 문구 그대로 보여 준다
        }
    }

    /// <param name="systemCulture">System일 때 따를 시스템 언어. 없으면 CurrentUICulture.</param>
    public void Apply(AppLanguage language, CultureInfo? systemCulture = null)
    {
        var culture = language switch
        {
            AppLanguage.Korean => Korean,
            AppLanguage.English => English,
            _ => (systemCulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName == "ko" ? Korean : English,
        };
        Language = language;
        Culture = culture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]")); // 인덱서 바인딩을 다시 그리게 한다
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>설정 파일의 값 → 언어. 모르는 값이면 System.</summary>
    public static AppLanguage Parse(string? value) =>
        Enum.TryParse<AppLanguage>(value, ignoreCase: true, out var language) && Enum.IsDefined(language)
            ? language
            : AppLanguage.System;
}
