namespace MoniMS.Core;

public static class AppPaths
{
    /// <summary>%APPDATA%\MoniMS, 리눅스는 ~/.config/MoniMS</summary>
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoniMS");
}
