using MoniMS.Core.Presets;

namespace MoniMS.Core.Desktop;

public interface IWallpaperService
{
    /// <summary>현재 배경화면을 읽고, 이미지 파일을 presetDirectory로 복사한다.</summary>
    WallpaperSettings Capture(string presetDirectory);

    void Apply(WallpaperSettings settings, string presetDirectory);
}

public interface IThemeService
{
    ThemeSettings Capture();

    void Apply(ThemeSettings settings);

    /// <summary>현재 Windows 강조색.</summary>
    Rgb GetAccentColor();

    /// <summary>OS 강조색이 바뀌었을 수 있을 때. 아무 스레드에서나 온다.</summary>
    event EventHandler? AccentColorChanged;
}

public sealed record IconApplyResult(int Moved, int Missing, bool AutoArrangeEnabled);

public interface IDesktopIconService
{
    DesktopIconLayout Capture();

    IconApplyResult Apply(DesktopIconLayout layout);
}
