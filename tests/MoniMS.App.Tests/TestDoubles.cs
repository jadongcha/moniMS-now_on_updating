using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.App.Imaging;
using MoniMS.App.Services;
using MoniMS.App.ViewModels;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using MoniMS.Core.SystemInfo;

namespace MoniMS.App.Tests;

/// <summary>대화상자 대신 미리 정해 둔 답을 돌려준다.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public bool Confirm { get; set; } = true;
    public string? Text { get; set; }
    public string? Image { get; set; }
    public IReadOnlyList<string> Folders { get; set; } = [];
    public List<string> Messages { get; } = [];

    /// <summary>설정하면 ConfirmAsync가 이 작업이 끝날 때까지 답하지 않는다 (확인 창이 열려 있는 동안을 흉내).</summary>
    public TaskCompletionSource<bool>? ConfirmGate { get; set; }

    /// <summary>설정하면 ConfirmAsync가 이 예외를 던진다 (숨긴 소유 창 등으로 대화상자를 못 띄운 경우).</summary>
    public Exception? ConfirmThrows { get; set; }

    public Task<bool> ConfirmAsync(string message, bool warning = false)
    {
        Messages.Add(message);
        if (ConfirmThrows is { } ex)
            throw ex;
        return ConfirmGate?.Task ?? Task.FromResult(Confirm);
    }

    public Task<string?> AskTextAsync(string title, string label, string initial) => Task.FromResult(Text);

    /// <summary>ShowErrorAsync로 받은 메시지.</summary>
    public List<string> ErrorMessages { get; } = [];

    /// <summary>설정하면 ShowErrorAsync가 이 작업이 끝날 때까지 닫히지 않는다 (오류 창이 열려 있는 동안을 흉내).</summary>
    public TaskCompletionSource? ErrorGate { get; set; }

    /// <summary>설정하면 ShowErrorAsync가 이 예외를 던진다.</summary>
    public Exception? ErrorThrows { get; set; }

    public Task ShowErrorAsync(string message)
    {
        ErrorMessages.Add(message);
        if (ErrorThrows is { } ex)
            throw ex;
        return ErrorGate?.Task ?? Task.CompletedTask;
    }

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
    public bool SupportsFileActions { get; set; } = all;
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

    public NowPlaying? Current { get; set; }
    public IReadOnlyList<MediaSessionInfo> Sessions { get; set; } = [];
    public bool IsAvailable { get; set; } = true;
    public int Acquired { get; private set; }
    public int Released { get; private set; }

    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    public void Acquire() => Acquired++;

    public void Release() => Released++;

    public int PlayPauses { get; private set; }
    public List<TimeSpan> SeekCalls { get; } = [];

    public Task PlayPauseAsync()
    {
        PlayPauses++;
        return Task.CompletedTask;
    }

    public Task NextAsync() => Task.CompletedTask;

    public Task PreviousAsync() => Task.CompletedTask;

    public Task SeekAsync(TimeSpan position)
    {
        SeekCalls.Add(position);
        return Task.CompletedTask;
    }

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

/// <summary>문(Gate)이 열릴 때까지 답하지 않는 대체 디코더 (읽기가 늦게 끝나는 경우를 흉내). 열리면 2×2 그림을 돌려준다.</summary>
internal sealed class GatedFallbackDecoder : IFallbackImageDecoder, IDisposable
{
    public ManualResetEventSlim Gate { get; } = new(false);

    public DecodedPixels? Decode(byte[] data, int maxSide)
    {
        // 테스트가 문을 열지 못하고 끝나도 영원히 기다리지 않는다
        Gate.Wait(TimeSpan.FromSeconds(10));
        return new DecodedPixels(2, 2, new byte[16]);
    }

    public void Dispose() => Gate.Dispose();
}

/// <summary>알림을 띄우는 대신 목록에 모은다.</summary>
internal sealed class FakeNotifier : INotifier
{
    public List<(string Title, string Message, bool Warning)> Sent { get; } = [];

    public void Notify(string title, string message, bool warning = false) => Sent.Add((title, message, warning));
}

/// <summary>저장 횟수를 센다.</summary>
internal sealed class CountingSettings(SettingsStore inner) : ISettingsStore
{
    public AppSettings Current => inner.Current;

    public int Saves { get; private set; }

    public void Save()
    {
        Saves++;
        inner.Save();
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

    /// <summary>창 기능은 가짜로 채운 음악 위젯 컨트롤러. Initialize를 부르지 않으면 창이 생기지 않는다.</summary>
    public static MediaWidgetController Media(ISettingsStore settings) =>
        new(settings, new FakeTheme(), new MediaWidgetViewModel(new FakeMedia(), new FakeVolume()), new FakeWidgetPlatform(),
            new FakeCapabilities(), NullLogger<MediaWidgetController>.Instance);

    /// <summary>창 기능은 가짜로 채운 파일 위젯 컨트롤러. Initialize를 부르지 않으면 창이 생기지 않는다.</summary>
    public static FileWidgetController Files(ISettingsStore settings) =>
        new(settings, new FakeTheme(), new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), new FakeFileShell(), NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance), new FakeFileShell(), new FakeDialogs(), new FakeCapabilities(), new FakeWidgetPlatform(),
            NullLogger<FileWidgetController>.Instance);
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

    /// <summary>설정하면 Start가 이 예외를 던진다 (시스템 정보를 못 읽은 경우).</summary>
    public Exception? StartThrows { get; set; }

    public void Start()
    {
        if (StartThrows is { } ex)
            throw ex;
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }
}

/// <summary>파일 동작 대신 호출을 기록한다. Throw에 예외를 넣으면 다음 동작이 그 예외로 실패한다.</summary>
internal sealed class FakeFileShell : IFileShell
{
    public List<string> Calls { get; } = [];
    public FileViewSettings ViewSettings { get; set; } = new(false, false, true);
    public IReadOnlyList<string> ClipboardPaths { get; set; } = [];
    public bool ClipboardCut { get; set; }
    public Exception? Throw { get; set; }
    public bool Result { get; set; } = true;

    /// <summary>설정하면 OS 메뉴가 열릴 때 이 동사를 고른 것처럼 handleVerb를 부른다 (결과는 VerbHandled).</summary>
    public string? MenuVerb { get; set; }

    public bool? VerbHandled { get; private set; }

    private void Record(string call)
    {
        Calls.Add(call);
        if (Throw is { } ex)
            throw ex;
    }

    public FileViewSettings GetViewSettings() => ViewSettings;

    public Task OpenAsync(string path, nint owner)
    {
        Record($"Open {path}");
        return Task.CompletedTask;
    }

    public Task OpenWithAsync(string path, nint owner)
    {
        Record($"OpenWith {path}");
        return Task.CompletedTask;
    }

    public Task OpenFolderAsync(string folder)
    {
        Record($"OpenFolder {folder}");
        return Task.CompletedTask;
    }

    public Task RevealAsync(string path)
    {
        Record($"Reveal {path}");
        return Task.CompletedTask;
    }

    public Task<bool> TransferAsync(IReadOnlyList<string> sources, string targetFolder, TransferAction action, nint owner)
    {
        Record($"Transfer {action} {string.Join('|', sources)} -> {targetFolder}");
        return Task.FromResult(Result);
    }

    public Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently, nint owner)
    {
        Record($"Delete{(permanently ? " permanently" : "")} {string.Join('|', paths)}");
        return Task.FromResult(Result);
    }

    public string Rename(string path, string newName)
    {
        Record($"Rename {path} -> {newName}");
        return Path.Combine(Path.GetDirectoryName(path) ?? "", newName);
    }

    public void SetClipboard(IReadOnlyList<string> paths, bool cut)
    {
        Record($"SetClipboard {(cut ? "cut" : "copy")} {string.Join('|', paths)}");
        ClipboardPaths = paths;
        ClipboardCut = cut;
    }

    public (IReadOnlyList<string> Paths, bool Cut) GetClipboard() => (ClipboardPaths, ClipboardCut);

    public bool ClipboardHasFiles() => ClipboardPaths.Count > 0;

    public void ClearClipboardIfStill(IReadOnlyList<string> paths)
    {
        Calls.Add($"ClearClipboardIfStill {string.Join('|', paths)}");
        if (ClipboardPaths.SequenceEqual(paths))
            ClipboardPaths = [];
    }

    public void CopyPaths(IEnumerable<string> paths) => Record($"CopyPaths {string.Join('|', paths)}");

    public void ShowItemsMenu(nint owner, IReadOnlyList<string> paths, int x, int y, bool extended, Func<string, bool>? handleVerb)
    {
        Record($"ItemsMenu {string.Join('|', paths)} at {x},{y}{(extended ? " extended" : "")}");
        if (MenuVerb is { } verb)
            VerbHandled = handleVerb?.Invoke(verb);
    }

    public void ShowFolderMenu(nint owner, string folder, int x, int y, bool extended) =>
        Record($"FolderMenu {folder} at {x},{y}{(extended ? " extended" : "")}");

    public void ShowProperties(nint owner, IReadOnlyList<string> paths) => Record($"Properties {string.Join('|', paths)}");
}

/// <summary>아이콘 대신 1×1 픽셀을 돌려준다. Available가 false면 null.</summary>
internal sealed class FakeFileIcons : IFileIconSource
{
    public bool Available { get; set; } = true;
    public int Loads { get; private set; }

    public FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes) =>
        new(isFolder ? "folder" : Path.GetExtension(path).ToLowerInvariant(), path, false, (int)attributes);

    public Task<DecodedPixels?> LoadAsync(FileIconRequest request)
    {
        Loads++;
        return Task.FromResult(Available ? new DecodedPixels(1, 1, [0x80, 0x80, 0x80, 0xFF]) : null);
    }

    public Task<string> GetDisplayNameAsync(string path) => Task.FromResult(FolderReader.FolderName(path));

    public void Dispose()
    {
    }
}

/// <summary>음량 가짜. App(앱)과 System(시스템) 상태를 들고 있고, 바꾼 값을 Sets에 기록한다.</summary>
internal sealed class FakeVolume : IAudioVolumeControl
{
    public VolumeState? App { get; set; }
    public VolumeState? System { get; set; }

    /// <summary>"System 0.5", "App 0.3", "SystemMute True", "AppMute False".</summary>
    public List<string> Sets { get; } = [];

    public VolumeState? GetSystem() => System;

    public bool SetSystem(float level)
    {
        Sets.Add($"System {level}");
        System = new VolumeState(level, System?.Muted ?? false);
        return true;
    }

    public bool SetSystemMute(bool mute)
    {
        Sets.Add($"SystemMute {mute}");
        System = new VolumeState(System?.Level ?? 0, mute);
        return true;
    }

    public VolumeState? GetApp(IReadOnlyCollection<string> processNames) => App;

    public bool SetApp(IReadOnlyCollection<string> processNames, float level)
    {
        Sets.Add($"App {level}");
        App = new VolumeState(level, App?.Muted ?? false);
        return true;
    }

    public bool SetAppMute(IReadOnlyCollection<string> processNames, bool mute)
    {
        Sets.Add($"AppMute {mute}");
        App = new VolumeState(App?.Level ?? 0, mute);
        return true;
    }
}

/// <summary>화면에 아무것도 띄우지 않고 메뉴 공급자, 구독 수, 호출을 기록하는 가짜 트레이 아이콘.</summary>
internal sealed class FakeTrayIcon : MoniMS.Core.Tray.ITrayIcon
{
    private EventHandler? _doubleClicked;

    public Func<IReadOnlyList<MoniMS.Core.Tray.TrayMenuItem>>? MenuProvider { get; set; }

    public int Subscribers { get; private set; }

    public int Shows { get; private set; }

    public int Disposes { get; private set; }

    public List<(string Title, string Message, bool Warning)> Notified { get; } = [];

    public event EventHandler? DoubleClicked
    {
        add
        {
            Subscribers++;
            _doubleClicked += value;
        }
        remove
        {
            Subscribers--;
            _doubleClicked -= value;
        }
    }

    public void RaiseDoubleClicked() => _doubleClicked?.Invoke(this, EventArgs.Empty);

    public void Show() => Shows++;

    public void Notify(string title, string message, bool warning) => Notified.Add((title, message, warning));

    public void Dispose() => Disposes++;
}
