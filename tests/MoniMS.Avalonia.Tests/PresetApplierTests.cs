using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

public sealed class PresetApplierTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-apply-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;

    public PresetApplierTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private PresetApplier Create(FakeTheme theme)
    {
        var service = new PresetService(new FakeStore(_dir), new FakeWallpaper(), theme, new FakeIcons(),
            new FakeWidget(), NullLogger<PresetService>.Instance);
        return new PresetApplier(service, _settings, NullLogger<PresetApplier>.Instance);
    }

    private static Preset ThemePreset() => new() { Theme = new ThemeSettings() };

    [Fact]
    public async Task Apply_records_the_last_applied_preset()
    {
        var applier = Create(new FakeTheme());
        var preset = ThemePreset();

        Assert.True(await applier.ApplyAsync(preset));

        Assert.Equal(preset.Id, _settings.Current.LastAppliedPresetId);
        Assert.Equal(preset.Id, new SettingsStore(_settingsPath).Current.LastAppliedPresetId);
    }

    [Fact]
    public async Task Second_apply_while_applying_returns_false()
    {
        var theme = new FakeTheme { Gate = new ManualResetEventSlim() };
        var applier = Create(theme);
        var first = ThemePreset();
        var second = ThemePreset();

        var running = applier.ApplyAsync(first);
        Assert.True(theme.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var rejected = await applier.ApplyAsync(second);
        theme.Gate!.Set();
        var accepted = await running;

        Assert.False(rejected);
        Assert.True(accepted);
        Assert.Equal(first.Id, _settings.Current.LastAppliedPresetId);

        // 끝난 뒤에는 다시 적용할 수 있다
        Assert.True(await applier.ApplyAsync(second));
        Assert.Equal(second.Id, _settings.Current.LastAppliedPresetId);
    }

    private sealed class FakeTheme : IThemeService
    {
        public ManualResetEventSlim? Gate { get; init; }
        public ManualResetEventSlim Entered { get; } = new();

        public ThemeSettings Capture() => new();

        public void Apply(ThemeSettings settings)
        {
            Entered.Set();
            Gate?.Wait(TimeSpan.FromSeconds(10));
        }

        public Rgb GetAccentColor() => default;

        public event EventHandler? AccentColorChanged { add { } remove { } }
    }

    private sealed class FakeWallpaper : IWallpaperService
    {
        public WallpaperSettings Capture(string presetDirectory) => new();

        public void Apply(WallpaperSettings settings, string presetDirectory)
        {
        }
    }

    private sealed class FakeIcons : IDesktopIconService
    {
        public DesktopIconLayout Capture() => new();

        public IconApplyResult Apply(DesktopIconLayout layout) => new(0, 0, false);
    }

    private sealed class FakeWidget : IWidgetLayoutHost
    {
        public WidgetLayout GetCurrentLayout() => new();

        public void ApplyLayout(WidgetLayout layout)
        {
        }
    }

    private sealed class FakeStore(string root) : IPresetStore
    {
        public string RootDirectory => root;

        public IReadOnlyList<Preset> GetAll() => [];

        public Preset? Get(string id) => null;

        public void Save(Preset preset)
        {
        }

        public void Delete(string id)
        {
        }

        public string GetPresetDirectory(string id) => Path.Combine(root, id);
    }
}
