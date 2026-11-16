using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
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

    private readonly FakeNotifier _notifier = new();

    private PresetApplier Create(FakeTheme theme, FakeIcons? icons = null)
    {
        var service = new PresetService(new FakeStore(_dir), new FakeWallpaper(), theme, icons ?? new FakeIcons(),
            new FakeWidget(), NullLogger<PresetService>.Instance);
        return new PresetApplier(service, _settings, _notifier, NullLogger<PresetApplier>.Instance);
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

    [Fact]
    public async Task Apply_notifies_success()
    {
        Localizer.Instance.Apply(AppLanguage.English);
        var applier = Create(new FakeTheme());

        await applier.ApplyAsync(new Preset { Name = "X", Theme = new ThemeSettings() });

        var sent = Assert.Single(_notifier.Sent);
        Assert.Equal(("Preset applied", "Applied 'X'.", false), sent);
    }

    [Fact]
    public async Task Apply_with_warnings_notifies_each_warning_on_its_own_line()
    {
        Localizer.Instance.Apply(AppLanguage.English);
        var applier = Create(new FakeTheme(), new FakeIcons { Result = new IconApplyResult(0, 2, true) });
        var preset = new Preset { Name = "X", Icons = new DesktopIconLayout() };

        await applier.ApplyAsync(preset);

        var sent = Assert.Single(_notifier.Sent);
        Assert.Equal("Applied 'X' with issues", sent.Title);
        Assert.Equal(Localizer.Instance["Preset.AutoArrange"] + "\n" +Localizer.Instance.Format("Preset.MissingIcons", 2), sent.Message);
        Assert.True(sent.Warning);
    }

    [Fact]
    public async Task IsApplying_is_true_only_while_applying()
    {
        var theme = new FakeTheme { Gate = new ManualResetEventSlim() };
        var applier = Create(theme);
        Assert.False(applier.IsApplying);

        var running = applier.ApplyAsync(ThemePreset());
        Assert.True(theme.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.True(applier.IsApplying);
        theme.Gate!.Set();
        await running;

        Assert.False(applier.IsApplying);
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

        public IconApplyResult Result { get; init; } = new(0, 0, false);

        public IconApplyResult Apply(DesktopIconLayout layout) => Result;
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
