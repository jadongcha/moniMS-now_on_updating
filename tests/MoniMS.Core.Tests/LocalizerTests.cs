using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using MoniMS.Core.Localization;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Core.Tests;

/// <summary><see cref="Localizer.Instance"/>를 바꾸는 테스트가 다른 테스트와 겹치지 않도록 한 컬렉션에 두고 병렬 실행을 끈다.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LocalizerInstanceDefinition
{
    public const string Name = "LocalizerInstance";
}

public class LocalizerTests
{
    [Theory]
    [InlineData("ko-KR", "ko")]
    [InlineData("ko", "ko")]
    [InlineData("en-US", "en")]
    [InlineData("ja-JP", "en")]
    [InlineData("", "en")] // "" = LANG=C
    public void System_language_is_korean_only_for_ko(string system, string expected)
    {
        var l = new Localizer();
        l.Apply(AppLanguage.System, CultureInfo.GetCultureInfo(system));
        Assert.Equal(expected, l.Culture.TwoLetterISOLanguageName is "ko" ? "ko" : "en");
        Assert.Equal(expected, l.Culture.Name);
    }

    [Fact]
    public void Default_is_english_even_on_a_korean_system()
    {
        var saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ko-KR");
            var l = new Localizer();
            Assert.Equal("Yes", l["Common.Yes"]);
            Assert.Equal(AppLanguage.English, l.Language);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void Korean_returns_korean_text()
    {
        var l = new Localizer();
        l.Apply(AppLanguage.Korean);
        Assert.Equal("예", l["Common.Yes"]);
        Assert.Equal("아니요", l["Common.No"]);
    }

    [Fact]
    public void Missing_key_returns_the_key() => Assert.Equal("No.Such.Key", new Localizer()["No.Such.Key"]);

    [Fact]
    public void Apply_raises_LanguageChanged_and_indexer_change()
    {
        var l = new Localizer();
        var changed = 0;
        string? property = null;
        l.LanguageChanged += (_, _) => changed++;
        l.PropertyChanged += (_, e) => property = e.PropertyName;

        l.Apply(AppLanguage.Korean);

        Assert.Equal(1, changed);
        Assert.Equal("Item[]", property);
    }

    [Fact]
    public void Format_does_not_parse_braces_in_arguments()
    {
        var text = new Localizer().Format("Preset.MissingFolders", "a{0}b");
        Assert.Contains("a{0}b", text);
    }

    [Theory]
    [InlineData("Klingon")]
    [InlineData(null)]
    [InlineData("")]
    public void Unknown_language_parses_as_system(string? v) => Assert.Equal(AppLanguage.System, Localizer.Parse(v));

    [Theory]
    [InlineData("English", AppLanguage.English)]
    [InlineData("korean", AppLanguage.Korean)]
    [InlineData("System", AppLanguage.System)]
    public void Known_language_names_parse(string v, AppLanguage expected) => Assert.Equal(expected, Localizer.Parse(v));

    private static Dictionary<string, string> Load(string culture)
    {
        var rm = new ResourceManager("MoniMS.Core.Localization.Strings", typeof(Localizer).Assembly);
        // 부모 문화권으로 넘어가지 않고 그 언어 파일에 있는 키만 본다 (영어는 기본 리소스 = Invariant)
        var set = rm.GetResourceSet(culture == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture), createIfNotExists: true, tryParents: false)!;
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void Both_languages_have_the_same_keys()
    {
        var en = Load("en");
        var ko = Load("ko");
        Assert.Equal(en.Keys.Order(), ko.Keys.Order());
        Assert.All(en, p => Assert.False(string.IsNullOrWhiteSpace(p.Value), p.Key));
        Assert.All(ko, p => Assert.False(string.IsNullOrWhiteSpace(p.Value), p.Key));
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        var en = Load("en");
        var ko = Load("ko");
        static string[] Holes(string s) => Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order().ToArray();
        foreach (var (key, value) in en)
            Assert.True(Holes(value).SequenceEqual(Holes(ko[key])), key);
    }

    private static string WriteSettings(string json)
    {
        var dir = Directory.CreateTempSubdirectory("moniMS-lang").FullName;
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public void Settings_with_an_unknown_language_keep_other_values()
    {
        var path = WriteSettings("""{"language":"Klingon","uiTheme":"Dark"}""");
        var store = new SettingsStore(path);
        Assert.Equal(UiTheme.Dark, store.Current.UiTheme);
        Assert.Equal("Klingon", store.Current.Language);
        Assert.False(File.Exists(path + ".broken"));
    }

    [Fact]
    public void Settings_with_a_null_language_keep_other_values()
    {
        var path = WriteSettings("""{"language":null,"uiTheme":"Dark"}""");
        var store = new SettingsStore(path);
        Assert.Equal(UiTheme.Dark, store.Current.UiTheme);
        Assert.Equal("System", store.Current.Language);
        Assert.False(File.Exists(path + ".broken"));
    }

    [Fact]
    public void Format_with_missing_arguments_does_not_throw() =>
        Assert.Equal("{0} failed: {1}", new Localizer().Format("Preset.Failed", "only one"));

    [Fact]
    public void Settings_with_a_non_string_language_keep_other_values()
    {
        var path = WriteSettings("""{"language":5,"uiTheme":"Dark"}""");
        var store = new SettingsStore(path);
        Assert.Equal(UiTheme.Dark, store.Current.UiTheme);
        Assert.Equal("System", store.Current.Language);
        Assert.False(File.Exists(path + ".broken"));
    }

    [Fact]
    public void Settings_language_defaults_to_system() => Assert.Equal("System", new AppSettings().Language);
}

[Collection(LocalizerInstanceDefinition.Name)]
public class LocalizedCoreTextTests
{
    private static void WithKorean(Action action)
    {
        Localizer.Instance.Apply(AppLanguage.Korean);
        try
        {
            action();
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Uptime_is_translated() =>
        WithKorean(() => Assert.Equal("1일, 2시간, 3분", Format.Uptime(new TimeSpan(1, 2, 3, 0))));

    [Fact]
    public void Temperature_line_is_translated() =>
        WithKorean(() => Assert.Equal("온도 58°C", Format.TemperatureLine(58.4)));

    [Fact]
    public void Uptime_is_english_again_after_restoring() =>
        Assert.Equal("1 day, 2 hours, 3 mins", Format.Uptime(new TimeSpan(1, 2, 3, 0)));
}
