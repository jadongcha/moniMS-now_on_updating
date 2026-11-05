using MoniMS.Core;

namespace MoniMS.Platform.Windows;

/// <summary>Windows에서는 모든 기능이 된다.</summary>
public sealed class WindowsPlatformCapabilities : IPlatformCapabilities
{
    public bool SupportsDesktopIcons => true;

    public bool SupportsPerAppVolume => true;
}
