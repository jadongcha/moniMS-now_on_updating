using MoniMS.Core;

namespace MoniMS.Platform.Windows;

/// <summary>Windows에서는 모든 기능이 된다.</summary>
public sealed class WindowsPlatformCapabilities : IPlatformCapabilities
{
    public bool SupportsDesktopIcons => true;

    public bool SupportsPerAppVolume => true;

    public bool SupportsWallpaper => true;

    public bool SupportsThemeColors => true;

    public bool SupportsMediaSessions => true;

    public bool SupportsStartupRegistration => true;

    public bool SupportsFileActions => true;
}
