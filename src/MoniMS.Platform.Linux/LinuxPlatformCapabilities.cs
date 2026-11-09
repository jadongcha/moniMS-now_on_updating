using MoniMS.Core;

namespace MoniMS.Platform.Linux;

/// <summary>리눅스는 아직 시스템 정보만 되고, 나머지는 Phase 5·6에서 하나씩 켠다.</summary>
public sealed class LinuxPlatformCapabilities : IPlatformCapabilities
{
    public bool SupportsDesktopIcons => false;

    public bool SupportsPerAppVolume => false;

    public bool SupportsWallpaper => false;

    public bool SupportsThemeColors => false;

    public bool SupportsMediaSessions => false;

    public bool SupportsStartupRegistration => false;

    public bool SupportsFileActions => false;
}
