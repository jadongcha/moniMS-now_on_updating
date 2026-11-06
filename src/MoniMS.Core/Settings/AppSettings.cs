using System.Text.Json;
using System.Text.Json.Serialization;
using MoniMS.Core.Presets;

namespace MoniMS.Core.Settings;

/// <summary>앱 전역 설정 (%APPDATA%\MoniMS\settings.json).</summary>
public sealed class AppSettings
{
    public const int CurrentVersion = 5;

    /// <summary>설정 파일 형식 버전. 기본값 0 = 버전 정보가 없던 예전 파일.</summary>
    public int Version { get; set; }

    /// <summary>현재 위젯 레이아웃. 프리셋을 적용하면 여기로 복사된다.</summary>
    public WidgetLayout Widget { get; set; } = new();

    /// <summary>현재 사진 위젯. 이미지를 고르기 전에는 ImagePath가 null이라 창이 뜨지 않는다.</summary>
    public ImageWidgetLayout ImageWidget { get; set; } = new();

    /// <summary>현재 파일 위젯. 폴더를 하나 이상 고르기 전에는 창이 뜨지 않는다.</summary>
    public FileWidgetLayout FileWidget { get; set; } = new();

    /// <summary>현재 음악 위젯. 처음에는 숨김.</summary>
    public MediaWidgetLayout MediaWidget { get; set; } = new();

    public string? LastAppliedPresetId { get; set; }

    /// <summary>설정 창 테마.</summary>
    public UiTheme UiTheme { get; set; } = UiTheme.Light;

    /// <summary>
    /// 표시 언어: "System", "English", "Korean". 문자열로 두어서 모르는 값이 있어도 설정 파일 전체가 초기화되지 않는다
    /// (해석은 <see cref="Localization.Localizer.Parse"/>).
    /// </summary>
    [JsonConverter(typeof(LenientStringConverter))]
    public string Language
    {
        get => _language;
        set => _language = value ?? "System"; // JSON null은 변환기를 거치지 않고 들어온다
    }

    private string _language = "System";

    /// <summary>측정 주기(ms).</summary>
    public int RefreshIntervalMs { get; set; } = 1000;
}

public enum UiTheme
{
    Light,
    Dark,
}

/// <summary>문자열이 아닌 값(숫자 등)은 기본값 "System"으로 읽는다. 예전·손상된 값 하나 때문에 설정 전체를 버리지 않기 위해서.</summary>
internal sealed class LenientStringConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return reader.GetString() ?? "System";
        reader.Skip(); // 객체·배열이면 통째로 건너뛴다
        return "System";
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
