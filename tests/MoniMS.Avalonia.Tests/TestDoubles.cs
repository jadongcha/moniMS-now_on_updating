using MoniMS.Avalonia.Services;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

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
