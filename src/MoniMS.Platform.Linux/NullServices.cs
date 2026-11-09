using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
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

/// <summary>리눅스 파일 동작은 Phase 6에서 만든다. 그때까지 아무것도 하지 않는다 (화면에서 숨겨져 불리지 않음).</summary>
internal sealed class NullFileShell : IFileShell
{
    // 파일 관리자 설정을 모르면 숨김·보호 파일은 감추고 삭제는 확인한다
    public FileViewSettings GetViewSettings() => new(false, false, true);

    public Task OpenAsync(string path, nint owner) => Task.CompletedTask;

    public Task OpenWithAsync(string path, nint owner) => Task.CompletedTask;

    public Task OpenFolderAsync(string folder) => Task.CompletedTask;

    public Task RevealAsync(string path) => Task.CompletedTask;

    public Task<bool> TransferAsync(IReadOnlyList<string> sources, string targetFolder, TransferAction action, nint owner) =>
        Task.FromResult(false);

    public Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently, nint owner) => Task.FromResult(false);

    public string Rename(string path, string newName) =>
        throw new PlatformNotSupportedException("File actions are not available on this platform yet.");

    public void SetClipboard(IReadOnlyList<string> paths, bool cut)
    {
    }

    public (IReadOnlyList<string> Paths, bool Cut) GetClipboard() => ([], false);

    public bool ClipboardHasFiles() => false;

    public void ClearClipboardIfStill(IReadOnlyList<string> paths)
    {
    }

    public void CopyPaths(IEnumerable<string> paths)
    {
    }

    public void ShowItemsMenu(nint owner, IReadOnlyList<string> paths, int x, int y, bool extended, Func<string, bool>? handleVerb)
    {
    }

    public void ShowFolderMenu(nint owner, string folder, int x, int y, bool extended)
    {
    }

    public void ShowProperties(nint owner, IReadOnlyList<string> paths)
    {
    }
}

/// <summary>아이콘을 읽을 방법이 아직 없어 아이콘 없이 이름만 보여 준다.</summary>
internal sealed class NullFileIconSource : IFileIconSource
{
    public FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes) =>
        new(isFolder ? "folder" : "file", path, false, (int)attributes);

    public Task<DecodedPixels?> LoadAsync(FileIconRequest request) => Task.FromResult<DecodedPixels?>(null);

    public Task<string> GetDisplayNameAsync(string path) => Task.FromResult(FolderReader.FolderName(path));

    public void Dispose()
    {
    }
}
