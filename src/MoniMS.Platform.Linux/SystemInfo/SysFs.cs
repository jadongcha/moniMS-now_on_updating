using System.Globalization;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>
/// /proc, /sys 파일 읽기. 파일이 없거나 권한이 없고, 드라이버가 읽기를 거부하는 일(EIO, ENODATA)이 흔해서
/// 실패는 예외가 아니라 null로 돌려준다.
/// </summary>
internal static class SysFs
{
    public static string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string? ReadTrimmed(string path)
    {
        var text = ReadText(path)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public static long? ReadLong(string path) =>
        long.TryParse(ReadTrimmed(path), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>장치가 런타임 절전 중인지. 이 파일 자체는 읽어도 장치를 깨우지 않는다.</summary>
    public static bool IsSleeping(string devicePath) =>
        ReadTrimmed(Path.Combine(devicePath, "power", "runtime_status")) == "suspended";

    /// <summary>폴더가 없거나 읽을 수 없으면 빈 목록. 이름순이라 결과가 항상 같은 순서다.</summary>
    public static IReadOnlyList<string> Directories(string path)
    {
        try
        {
            // /sys/class의 항목은 폴더로 연결되는 심볼릭 링크인데, 유닉스에서는 이것도 폴더로 나온다
            var directories = Directory.GetDirectories(path);
            Array.Sort(directories, StringComparer.Ordinal);
            return directories;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>폴더가 없거나 읽을 수 없으면 빈 목록.</summary>
    public static IReadOnlyList<string> Files(string path, string pattern)
    {
        try
        {
            return Directory.GetFiles(path, pattern);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
