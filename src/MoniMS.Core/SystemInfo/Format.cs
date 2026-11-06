using System.Globalization;
using MoniMS.Core.Localization;

namespace MoniMS.Core.SystemInfo;

public static class Format
{
    private static readonly string[] ByteUnits = ["B", "KB", "MB", "GB", "TB"];

    public static string Bytes(double bytes, int decimals = 1)
    {
        var unit = 0;
        while (bytes >= 1024 && unit < ByteUnits.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }
        return unit == 0
            ? $"{bytes:0} {ByteUnits[unit]}"
            : bytes.ToString("F" + decimals, CultureInfo.InvariantCulture) + " " + ByteUnits[unit];
    }

    public static string Speed(double bytesPerSec) => Bytes(bytesPerSec) + "/s";

    public static string Temperature(double celsius) => celsius.ToString("0", CultureInfo.InvariantCulture) + "°C";

    /// <summary>위젯의 온도 줄. 온도를 모르면 null이고 위젯은 줄을 숨긴다.</summary>
    public static string? TemperatureLine(double? celsius) => celsius is { } c ? Localizer.Instance.Format("Widget.TemperatureLine", Temperature(c)) : null;

    /// <summary>"1 day, 2 hours, 38 mins" (1이면 단수).</summary>
    public static string Uptime(TimeSpan t)
    {
        var time = $"{Count(t.Hours, "Hour")}, {Count(t.Minutes, "Minute")}";
        return t.TotalDays >= 1 ? $"{Count((int)t.TotalDays, "Day")}, {time}" : time;
    }

    private static string Count(int n, string unit) =>
        Localizer.Instance.Format($"Uptime.{unit}.{(n == 1 ? "One" : "Other")}", n);
}
