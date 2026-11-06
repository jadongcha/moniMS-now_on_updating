using MoniMS.Core.Desktop;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Platform.Linux;

// 리눅스에서 아직 만들지 않은 기능의 빈 구현. 오류를 내지 않고 빈 값을 돌려주며,
// 화면에서는 IPlatformCapabilities가 꺼져 있어서 숨겨진다.

internal sealed class NullWallpaperService : IWallpaperService
{
    public WallpaperSettings Capture(string presetDirectory) => new();

    public void Apply(WallpaperSettings settings, string presetDirectory)
    {
    }
}

internal sealed class NullThemeService : IThemeService
{
    /// <summary>시스템 강조색을 모를 때 쓰는 기본 파랑.</summary>
    private static readonly Rgb DefaultAccent = new(0x60, 0xA5, 0xFA);

    public ThemeSettings Capture() => new();

    public void Apply(ThemeSettings settings)
    {
    }

    public Rgb GetAccentColor() => DefaultAccent;

    public event EventHandler? AccentColorChanged
    {
        add { }
        remove { }
    }
}

internal sealed class NullDesktopIconService : IDesktopIconService
{
    public DesktopIconLayout Capture() => new();

    public IconApplyResult Apply(DesktopIconLayout layout) => new(0, 0, false);
}

internal sealed class NullMediaSessionSource : IMediaSessionSource
{
    // 이벤트를 알릴 일이 없다
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public NowPlaying? Current => null;

    public IReadOnlyList<MediaSessionInfo> Sessions { get; } = [];

    public bool IsAvailable => false;

    public void Acquire()
    {
    }

    public void Release()
    {
    }

    public Task PlayPauseAsync() => Task.CompletedTask;

    public Task NextAsync() => Task.CompletedTask;

    public Task PreviousAsync() => Task.CompletedTask;

    public Task SeekAsync(TimeSpan position) => Task.CompletedTask;

    public void ShowNextSession()
    {
    }

    public void Dispose()
    {
    }
}

internal sealed class NullAudioVolumeControl : IAudioVolumeControl
{
    public VolumeState? GetSystem() => null;

    public bool SetSystem(float level) => false;

    public bool SetSystemMute(bool mute) => false;

    public VolumeState? GetApp(IReadOnlyCollection<string> processNames) => null;

    public bool SetApp(IReadOnlyCollection<string> processNames, float level) => false;

    public bool SetAppMute(IReadOnlyCollection<string> processNames, bool mute) => false;
}

internal sealed class NullStartupRegistration : IStartupRegistration
{
    public bool IsEnabled => false;

    public void Set(bool enabled, string executablePath)
    {
    }
}

internal sealed class NullWidgetWindowPlatform : IWidgetWindowPlatform
{
    public event EventHandler? DesktopRestarted
    {
        add { }
        remove { }
    }

    public event EventHandler<bool>? SessionLockChanged
    {
        add { }
        remove { }
    }

    public void Apply(nint handle, WidgetWindowOptions options)
    {
    }

    public void SetClickThrough(nint handle, bool enabled)
    {
    }

    public nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam) => null;

    public bool IsOccluded(nint handle) => false;

    public void Forget(nint handle)
    {
    }
}

/// <summary>리눅스에는 SkiaSharp 밖의 대체 디코더가 없다 (TIFF는 Windows에서만, WIC로 읽는다).</summary>
internal sealed class NullImageDecoder : IFallbackImageDecoder
{
    public DecodedPixels? Decode(byte[] data, int maxSide) => null;
}
