using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Avalonia.Tests;

/// <summary>대화상자 대신 미리 정해 둔 답을 돌려준다.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public bool Confirm { get; set; } = true;
    public string? Text { get; set; }
    public string? Image { get; set; }
    public IReadOnlyList<string> Folders { get; set; } = [];
    public List<string> Messages { get; } = [];

    public Task<bool> ConfirmAsync(string message, bool warning = false)
    {
        Messages.Add(message);
        return Task.FromResult(Confirm);
    }

    public Task<string?> AskTextAsync(string title, string label, string initial) => Task.FromResult(Text);

    public Task<string?> PickImageAsync() => Task.FromResult(Image);

    public Task<IReadOnlyList<string>> PickFoldersAsync() => Task.FromResult(Folders);
}

internal sealed class FakeCapabilities(bool all = true) : IPlatformCapabilities
{
    public bool SupportsDesktopIcons { get; set; } = all;
    public bool SupportsPerAppVolume { get; set; } = all;
    public bool SupportsWallpaper { get; set; } = all;
    public bool SupportsThemeColors { get; set; } = all;
    public bool SupportsMediaSessions { get; set; } = all;
    public bool SupportsStartupRegistration { get; set; } = all;
}

internal sealed class FakeTheme : IThemeService
{
    public Rgb Accent { get; set; } = new(0x00, 0x78, 0xD4);
    public int Captures { get; private set; }

    public ThemeSettings Capture()
    {
        Captures++;
        return new ThemeSettings();
    }

    public void Apply(ThemeSettings settings)
    {
    }

    public Rgb GetAccentColor() => Accent;

    public event EventHandler? AccentColorChanged;

    public void RaiseAccentChanged() => AccentColorChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>강조색 이벤트 구독자 수 (구독 해제 확인용).</summary>
    public int AccentSubscribers => AccentColorChanged?.GetInvocationList().Length ?? 0;
}

/// <summary>위젯 창 OS 기능 가짜. 호출을 순서대로 기록하고, Throw면 모든 메서드가 (기록한 뒤) 예외를 던진다.</summary>
internal sealed class FakeWidgetPlatform : IWidgetWindowPlatform
{
    public bool Throw { get; set; }
    public bool Occluded { get; set; }

    /// <summary>호출 순서: "Apply", "ClickThrough:True", "Forget", "IsOccluded".</summary>
    public List<string> Calls { get; } = [];
    public List<(nint Handle, WidgetWindowOptions Options)> Applied { get; } = [];
    public List<(nint Handle, bool Enabled)> ClickThrough { get; } = [];
    public List<nint> Forgotten { get; } = [];

    public event EventHandler? DesktopRestarted;
    public event EventHandler<bool>? SessionLockChanged;

    public int DesktopRestartedSubscribers => DesktopRestarted?.GetInvocationList().Length ?? 0;
    public int SessionLockSubscribers => SessionLockChanged?.GetInvocationList().Length ?? 0;

    public void RaiseDesktopRestarted() => DesktopRestarted?.Invoke(this, EventArgs.Empty);

    public void RaiseSessionLock(bool locked) => SessionLockChanged?.Invoke(this, locked);

    public void Apply(nint handle, WidgetWindowOptions options)
    {
        Calls.Add("Apply");
        Applied.Add((handle, options));
        Fail();
    }

    public void SetClickThrough(nint handle, bool enabled)
    {
        Calls.Add("ClickThrough:" + enabled);
        ClickThrough.Add((handle, enabled));
        Fail();
    }

    public nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam)
    {
        Fail();
        return null;
    }

    public bool IsOccluded(nint handle)
    {
        Calls.Add("IsOccluded");
        Fail();
        return Occluded;
    }

    public void Forget(nint handle)
    {
        Calls.Add("Forget");
        Forgotten.Add(handle);
        Fail();
    }

    private void Fail()
    {
        if (Throw)
            throw new InvalidOperationException("fake platform failure");
    }
}

internal sealed class FakeWallpaper : IWallpaperService
{
    public int Captures { get; private set; }

    public WallpaperSettings Capture(string presetDirectory)
    {
        Captures++;
        return new WallpaperSettings();
    }

    public void Apply(WallpaperSettings settings, string presetDirectory)
    {
    }
}

internal sealed class FakeIcons : IDesktopIconService
{
    public int Captures { get; private set; }

    public DesktopIconLayout Capture()
    {
        Captures++;
        return new DesktopIconLayout();
    }

    public IconApplyResult Apply(DesktopIconLayout layout) => new(0, 0, false);
}

internal sealed class FakeStartup : IStartupRegistration
{
    public bool IsEnabled { get; private set; }
    public int Calls { get; private set; }

    public void Set(bool enabled, string executablePath)
    {
        IsEnabled = enabled;
        Calls++;
    }
}

/// <summary>프리셋을 메모리에 들고 있는 저장소. 프리셋 폴더만 임시 폴더에 만든다.</summary>
internal sealed class MemoryPresetStore(string root) : IPresetStore
{
    public Dictionary<string, Preset> Items { get; } = [];

    /// <summary>값이 있으면 Save가 이 오류를 던진다 (저장 실패 시험용).</summary>
    public Exception? SaveError { get; set; }

    public string RootDirectory => root;

    public IReadOnlyList<Preset> GetAll() => Items.Values.ToList();

    public Preset? Get(string id) => Items.GetValueOrDefault(id);

    public void Save(Preset preset)
    {
        if (SaveError is not null)
            throw SaveError;
        Items[preset.Id] = preset;
    }

    public void Delete(string id) => Items.Remove(id);

    public string GetPresetDirectory(string id)
    {
        var dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        return dir;
    }
}

internal sealed class FakeMedia : IMediaSessionSource
{
    public event EventHandler? Changed;

    public NowPlaying? Current => null;
    public IReadOnlyList<MediaSessionInfo> Sessions { get; set; } = [];
    public bool IsAvailable { get; set; } = true;
    public int Acquired { get; private set; }
    public int Released { get; private set; }

    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    public void Acquire() => Acquired++;

    public void Release() => Released++;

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

/// <summary>대체 디코더 가짜. Result를 돌려주고(Throw면 예외), 받은 maxSide를 기록한다.</summary>
internal sealed class FakeFallbackDecoder(DecodedPixels? result = null) : IFallbackImageDecoder
{
    public DecodedPixels? Result { get; set; } = result;
    public bool Throw { get; set; }
    public List<int> Calls { get; } = [];

    public DecodedPixels? Decode(byte[] data, int maxSide)
    {
        Calls.Add(maxSide);
        if (Throw)
            throw new InvalidOperationException("fake decoder failure");
        return Result;
    }
}

/// <summary>로그를 목록에 모은다.</summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public int Warnings => Entries.Count(e => e.Level == LogLevel.Warning);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}

/// <summary>창 기능은 가짜로 채운 정보 위젯 컨트롤러 (창 없이 상태만 쓰는 테스트용).</summary>
internal static class TestControllers
{
    public static InfoWidgetController Info(ISettingsStore settings) =>
        new(settings, new InfoWidgetViewModel(new FakeSystemMonitor()), new FakeTheme(), new FakeWidgetPlatform(),
            NullLogger<InfoWidgetController>.Instance);

    /// <summary>창 기능은 가짜로 채운 사진 위젯 컨트롤러. Initialize를 부르지 않으면 창이 생기지 않는다.</summary>
    public static ImageWidgetController Image(ISettingsStore settings, ImageStore store) =>
        new(settings, store, TestLoaders.Create(), new FakeTheme(), new FakeWidgetPlatform(),
            NullLogger<ImageWidgetController>.Instance);
}

internal static class TestLoaders
{
    /// <summary>대체 디코더가 없는(항상 null) 불러오기.</summary>
    public static ImageLoader Create() => new(new FakeFallbackDecoder(), NullLogger<ImageLoader>.Instance);
}

/// <summary>측정값을 직접 밀어 넣는 가짜 시스템 모니터. Raise는 호출한 스레드에서 이벤트를 낸다.</summary>
internal sealed class FakeSystemMonitor(StaticSystemInfo? info = null) : ISystemMonitor
{
    public StaticSystemInfo StaticInfo { get; set; } = info ?? new StaticSystemInfo(
        "PC", "user", "Windows 11", "24H2", "26100", "Test CPU", 8, "Test Board",
        [new GpuAdapterInfo("Test GPU", 4UL << 30)], 16UL << 30);

    public SystemSnapshot? Latest { get; set; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);

    public event EventHandler<SystemSnapshot>? SnapshotUpdated;

    public void Raise(SystemSnapshot snapshot)
    {
        Latest = snapshot;
        SnapshotUpdated?.Invoke(this, snapshot);
    }

    public void Start()
    {
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }
}
