namespace MoniMS.Core;

public static class AppPaths
{
    /// <summary>%APPDATA%\MoniMS, 리눅스는 ~/.config/MoniMS. 항상 절대 경로이며 폴더 생성은 쓰는 쪽이 한다.</summary>
    public static string DataDirectory { get; } = ComputeDataDirectory(
        // DoNotVerify: 폴더가 아직 없어도 빈 문자열 대신 경로를 돌려준다
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify));

    /// <summary>응용 데이터 폴더가 비어 있으면 홈 아래 .config를 쓴다. 상대 경로가 되는 일이 없게 한다.</summary>
    public static string ComputeDataDirectory(string appDataFolder, string homeFolder)
    {
        var baseFolder = appDataFolder;
        if (string.IsNullOrEmpty(baseFolder) || !Path.IsPathRooted(baseFolder))
        {
            // 홈도 비어 있으면 임시 폴더로 물러난다 (상대 경로보다 낫다)
            var home = !string.IsNullOrEmpty(homeFolder) && Path.IsPathRooted(homeFolder) ? homeFolder : Path.GetTempPath();
            baseFolder = Path.Combine(home, ".config");
        }
        return Path.Combine(baseFolder, "MoniMS");
    }
}
