using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Tests;

public sealed class TrayMenuBuilderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-tray-" + Guid.NewGuid().ToString("N"));
    private readonly MemoryPresetStore _store;
    private readonly SettingsStore _settings;
    private readonly FakeNotifier _notifier = new();
    private readonly FakeCapabilities _caps = new();
    private readonly ListLogger<TrayMenuBuilder> _log = new();
    private readonly FakeTheme _theme = new();
    private readonly Widget _info = new(), _image = new() { Available = false }, _files = new() { Available = false }, _media = new();
    private int _showSettings, _exits;

    public TrayMenuBuilderTests()
    {
        Directory.CreateDirectory(_dir);
        Localizer.Instance.Apply(AppLanguage.English);
        _store = new MemoryPresetStore(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
    }

    public void Dispose()
    {
        Localizer.Instance.Apply(AppLanguage.English);
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>상태를 들고 호출을 기록하는 가짜 위젯.</summary>
    private sealed class Widget
    {
        public bool Visible { get; set; } = true;
        public bool Available { get; set; } = true;
        public bool Edit { get; set; }
        public List<string> Calls { get; } = [];

        public TrayWidget ToTray() => new(() => Visible, () => Available, () => Edit,
            v => { Calls.Add("SetVisible:" + v); Visible = v; }, e => { Calls.Add("SetEditMode:" + e); Edit = e; });
    }

    private TrayMenuBuilder CreateWith(IThemeService theme, Func<DateTime>? now = null)
    {
        var service = new PresetService(_store, new FakeWallpaper(), theme, new FakeIcons(), new FakeWidgetHost(),
            NullLogger<PresetService>.Instance);
        var applier = new PresetApplier(service, _settings, _notifier, NullLogger<PresetApplier>.Instance);
        var widgets = new TrayWidgets(_info.ToTray(), _image.ToTray(), _files.ToTray(), _media.ToTray());
        return new TrayMenuBuilder(service, applier, _settings, widgets, _caps, _notifier, () => _showSettings++, () => _exits++, _log)
        {
            Now = now ?? (() => new DateTime(2026, 11, 16, 14, 30, 0)),
        };
    }

    private TrayMenuBuilder Create() => CreateWith(_theme);

    private static TrayMenuItem Find(IReadOnlyList<TrayMenuItem> menu, string text) => menu.Single(i => i.Text == text);

    private sealed class FakeWidgetHost : IWidgetLayoutHost
    {
        public WidgetLayout GetCurrentLayout() => new();

        public void ApplyLayout(WidgetLayout layout)
        {
        }
    }

    [Fact]
    public void Builds_the_wpf_order()
    {
        var menu = Create().Build();

        var texts = menu.Select(i => i.IsSeparator ? "---" : i.Text).ToArray();
        Assert.Equal(["MoniMS", "---", "Apply preset", "Save current desktop as preset", "---", "Show widget", "Show image widget",
            "Show file widget", "Show media widget", "Edit widgets (move & resize)", "---", "Settings & presets...", "Exit"], texts);
        Assert.True(menu[0].IsBold);
        Assert.False(menu[0].IsEnabled);
    }

    [Fact]
    public void Preset_submenu_checks_the_last_applied()
    {
        var first = new Preset { Name = "A" };
        var second = new Preset { Name = "B" };
        _store.Items[first.Id] = first;
        _store.Items[second.Id] = second;
        _settings.Current.LastAppliedPresetId = second.Id;

        var children = Find(Create().Build(), "Apply preset").Children!;

        Assert.False(children.Single(c => c.Text == "A").IsChecked);
        Assert.True(children.Single(c => c.Text == "B").IsChecked);
    }

    [Fact]
    public void Empty_preset_list_shows_a_disabled_placeholder()
    {
        var children = Find(Create().Build(), "Apply preset").Children!;

        var only = Assert.Single(children);
        Assert.Equal("(no saved presets)", only.Text);
        Assert.False(only.IsEnabled);
    }

    [Fact]
    public async Task Applying_disables_the_preset_menu()
    {
        var gate = new ManualResetEventSlim();
        var entered = new ManualResetEventSlim();
        var service = new PresetService(_store, new FakeWallpaper(), new GateTheme(gate, entered), new FakeIcons(), new FakeWidgetHost(),
            NullLogger<PresetService>.Instance);
        var applier = new PresetApplier(service, _settings, _notifier, NullLogger<PresetApplier>.Instance);
        var widgets = new TrayWidgets(_info.ToTray(), _image.ToTray(), _files.ToTray(), _media.ToTray());
        var builder = new TrayMenuBuilder(service, applier, _settings, widgets, _caps, _notifier, () => { }, () => { }, _log);

        var running = applier.ApplyAsync(new Preset { Theme = new ThemeSettings() });
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var item = Find(builder.Build(), "Applying preset...");
        gate.Set();
        await running;

        Assert.False(item.IsEnabled);
        Assert.Contains(builder.Build(), i => i.Text == "Apply preset" && i.IsEnabled);
    }

    private sealed class GateTheme(ManualResetEventSlim gate, ManualResetEventSlim entered) : IThemeService
    {
        public ThemeSettings Capture() => new();

        public void Apply(ThemeSettings settings)
        {
            entered.Set();
            gate.Wait(TimeSpan.FromSeconds(10));
        }

        public Rgb GetAccentColor() => default;

        public event EventHandler? AccentColorChanged { add { } remove { } }
    }

    [Fact]
    public void Image_and_file_items_are_disabled_until_available()
    {
        _image.Visible = true;
        _files.Visible = true;

        var menu = Create().Build();

        var image = Find(menu, "Show image widget");
        Assert.False(image.IsEnabled);
        Assert.False(image.IsChecked);
        var files = Find(menu, "Show file widget");
        Assert.False(files.IsEnabled);
        Assert.False(files.IsChecked);

        _image.Available = true;
        var enabled = Find(Create().Build(), "Show image widget");
        Assert.True(enabled.IsEnabled);
        Assert.True(enabled.IsChecked);
    }

    [Fact]
    public void Toggle_flips_visibility()
    {
        var item = Find(Create().Build(), "Show widget");
        Assert.True(item.IsChecked);

        item.Click!();

        Assert.Equal(["SetVisible:False"], _info.Calls);
    }

    [Fact]
    public void Edit_on_shows_hidden_widgets_and_enables_edit_like_wpf()
    {
        _info.Visible = false;
        _image.Available = true;
        _image.Visible = false;
        _files.Available = false;
        _media.Visible = false;

        Find(Create().Build(), "Edit widgets (move & resize)").Click!();

        Assert.Equal(["SetVisible:True", "SetEditMode:True"], _info.Calls);
        Assert.Equal(["SetVisible:True", "SetEditMode:True"], _image.Calls);
        Assert.Empty(_files.Calls);
        Assert.Empty(_media.Calls);
    }

    [Fact]
    public void Edit_off_turns_off_every_widget()
    {
        _media.Edit = true;
        _files.Available = true;
        _image.Available = false;
        var item = Find(Create().Build(), "Edit widgets (move & resize)");
        Assert.True(item.IsChecked);

        item.Click!();

        Assert.Equal(["SetEditMode:False"], _info.Calls);
        Assert.Equal(["SetEditMode:False"], _files.Calls);
        Assert.Equal(["SetEditMode:False"], _media.Calls);
        Assert.Empty(_image.Calls);
    }

    [Fact]
    public void Media_item_is_hidden_when_media_is_unsupported()
    {
        _caps.SupportsMediaSessions = false;
        _media.Visible = true;
        var menu = Create().Build();

        Assert.DoesNotContain(menu, i => i.Text == "Show media widget");
        Find(menu, "Edit widgets (move & resize)").Click!();

        Assert.Empty(_media.Calls);
    }

    [Fact]
    public void Save_captures_supported_parts_and_notifies()
    {
        _caps.SupportsThemeColors = false;

        Find(Create().Build(), "Save current desktop as preset").Click!();

        var saved = Assert.Single(_store.Items.Values);
        Assert.Equal("Preset 11-16 14:30", saved.Name);
        Assert.Null(saved.Theme);
        Assert.Equal(0, _theme.Captures);
        Assert.Equal(("Preset saved", "Saved as 'Preset 11-16 14:30'. You can rename it in Settings.", false), Assert.Single(_notifier.Sent));
    }

    [Fact]
    public async Task Apply_failure_notifies_an_error()
    {
        // 테마 오류는 PresetService가 경고로 삼키므로, 적용 뒤 설정 저장이 실패하는 경우로 시험한다
        var failing = new FailingSettings(_settings);
        var service = new PresetService(_store, new FakeWallpaper(), _theme, new FakeIcons(), new FakeWidgetHost(),
            NullLogger<PresetService>.Instance);
        var applier = new PresetApplier(service, failing, _notifier, NullLogger<PresetApplier>.Instance);
        var widgets = new TrayWidgets(_info.ToTray(), _image.ToTray(), _files.ToTray(), _media.ToTray());
        var builder = new TrayMenuBuilder(service, applier, failing, widgets, _caps, _notifier, () => { }, () => { }, _log);

        await builder.ApplyFromTrayAsync(new Preset { Name = "X", Theme = new ThemeSettings() });

        Assert.Equal(("Error", "disk full", true), Assert.Single(_notifier.Sent));
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Error);
    }

    private sealed class FailingSettings(SettingsStore inner) : ISettingsStore
    {
        public AppSettings Current => inner.Current;

        public void Save() => throw new IOException("disk full");
    }

    [Fact]
    public void Rebuilds_text_after_a_language_change()
    {
        var builder = Create();
        Localizer.Instance.Apply(AppLanguage.Korean);

        var menu = builder.Build();

        Assert.Contains(menu, i => i.Text == "프리셋 적용");
        Assert.Contains(menu, i => i.Text == "끝내기");
    }

    [Fact]
    public void Settings_and_exit_call_the_given_actions()
    {
        var menu = Create().Build();

        Find(menu, "Settings & presets...").Click!();
        Find(menu, "Exit").Click!();

        Assert.Equal(1, _showSettings);
        Assert.Equal(1, _exits);
    }
}
