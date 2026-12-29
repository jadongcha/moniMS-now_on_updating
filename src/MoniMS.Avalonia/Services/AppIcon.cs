using Avalonia.Platform;

namespace MoniMS.Avalonia.Services;

/// <summary>앱 아이콘(.ico). 트레이 아이콘이 쓴다.</summary>
public static class AppIcon
{
    private static readonly Uri IconUri = new("avares://MoniMS.Avalonia/Assets/moniMS.ico");

    /// <summary>앱 리소스에 넣어 둔 .ico 파일의 바이트.</summary>
    public static byte[] ReadBytes()
    {
        using var stream = AssetLoader.Open(IconUri);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
