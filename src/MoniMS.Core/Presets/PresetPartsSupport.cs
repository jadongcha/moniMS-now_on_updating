namespace MoniMS.Core.Presets;

/// <summary>이 OS에서 저장·적용할 수 있는 프리셋 항목.</summary>
public static class PresetPartsSupport
{
    /// <summary>안 되는 항목은 저장하지도, 덮어쓰지도 않는다. 위젯(정보·사진·파일)은 항상 된다.</summary>
    public static PresetParts For(IPlatformCapabilities caps) =>
        (caps.SupportsWallpaper ? PresetParts.Wallpaper : 0) | (caps.SupportsThemeColors ? PresetParts.Theme : 0)
        | (caps.SupportsDesktopIcons ? PresetParts.Icons : 0) | PresetParts.Widget | PresetParts.ImageWidget
        | PresetParts.FileWidget | (caps.SupportsMediaSessions ? PresetParts.MediaWidget : 0);
}
