using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>설정 창 view model. 설정·프리셋은 임시 폴더, 바탕화면·테마·아이콘은 가짜.</summary>
public sealed class ManagerViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-mgr-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly SettingsStore _settings;
    private readonly MemoryPresetStore _store;
    private readonly FakeWallpaper _wallpaper = new();
    private readonly FakeTheme _theme = new();
    private readonly FakeIcons _icons = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeMedia _media = new();
    private readonly FakeStartup _startup = new();
    private readonly InfoWidgetController _widget;
    private readonly List<ManagerViewModel> _created = [];
    private FakeCapabilities _caps = new();
    private UiTheme? _appliedTheme;
    private bool _installed = true;

    public ManagerViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new SettingsStore(_settingsPath);
        _store = new MemoryPresetStore(Path.Combine(_dir, "presets"));
        _widget = TestControllers.Info(_settings);
    }

    public void Dispose()
    {
        foreach (var vm in _created)
            vm.Detach();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    private ManagerViewModel Create()
    {
        var image = TestControllers.Image(_settings, new ImageStore(Path.Combine(_dir, "images")));
        var files = TestControllers.Files(_settings);
        var media = TestControllers.Media(_settings);
        var service = new PresetService(_store, _wallpaper, _theme, _icons, _widget, NullLogger<PresetService>.Instance,
            image, files, media);
        var vm = new ManagerViewModel(
            service, _widget, new PresetApplier(service, _settings, new FakeNotifier(), NullLogger<PresetApplier>.Instance), _settings,
            new UpdateService(NullLogger<UpdateService>.Instance),
            new ImageWidgetViewModel(image, _dialogs, TestLoaders.Create(), 1920),
            _theme,
            new FileWidgetSettingsViewModel(files, _dialogs),
            new MediaWidgetSettingsViewModel(media, _media, _theme),
            _startup, _dialogs, _caps, t => _appliedTheme = t, TestLoaders.Create(), () => new PreviewScreen(0, 0, 0),
            systemFonts: ["Alpha", "Beta"],
            startupRegistrationAllowed: _installed);
        _created.Add(vm);
        return vm;
    }

    /// <summary>프리셋 하나를 저장해 목록에 올린다.</summary>
    private ManagerViewModel CreateWithPreset(string name = "Mine")
    {
        var vm = Create();
        vm.NewPresetName = name;
        vm.SaveNewCommand.Execute(null);
        return vm;
    }

    [AvaloniaFact]
    public void Changing_language_applies_and_saves()
    {
        try
        {
            var vm = Create();

            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            Assert.Equal(AppLanguage.Korean, Localizer.Instance.Language);
            Assert.Equal("ko", Localizer.Instance.Culture.TwoLetterISOLanguageName);
            Assert.Equal("Korean", _settings.Current.Language);
            Assert.Equal("Korean", Reload().Language);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Languages_show_each_name_in_its_own_language()
    {
        try
        {
            var vm = Create();

            Assert.Equal([AppLanguage.System, AppLanguage.English, AppLanguage.Korean], vm.Languages.Select(l => l.Value));
            Assert.Equal(["System", "English", "한국어"], vm.Languages.Select(l => l.DisplayName));

            vm.SelectedLanguage = vm.Languages[2];

            Assert.Equal(["시스템", "English", "한국어"], vm.Languages.Select(l => l.DisplayName));
            Assert.Equal(AppLanguage.Korean, vm.SelectedLanguage.Value);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Selected_language_starts_from_the_saved_setting()
    {
        _settings.Current.Language = "Korean";

        var vm = Create();

        Assert.Equal(AppLanguage.Korean, vm.SelectedLanguage.Value);
        Assert.Equal("Korean", _settings.Current.Language);
    }

    [AvaloniaFact]
    public void Changing_language_keeps_typed_name_and_selection()
    {
        try
        {
            var vm = CreateWithPreset("Mine");
            vm.NewPresetName = "typing";
            var selected = vm.SelectedPreset;
            Assert.NotNull(selected);

            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            Assert.Equal("typing", vm.NewPresetName);
            Assert.Same(selected, vm.SelectedPreset);
            Assert.Equal("Mine", vm.SelectedPreset!.Name);
            Assert.Equal(AppLanguage.Korean, vm.SelectedLanguage.Value);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Status_is_not_cleared_by_a_language_change()
    {
        try
        {
            var vm = CreateWithPreset("Mine");
            Assert.Equal("Saved 'Mine'", vm.Status);

            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            Assert.Equal("Saved 'Mine'", vm.Status);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Parts_text_and_section_names_follow_the_language()
    {
        try
        {
            var vm = CreateWithPreset();
            Assert.Equal("Wallpaper · Theme · Icon layout · Widget · Image widget · File widget · Media widget", vm.Presets[0].PartsText);
            Assert.Equal("System info (OS · CPU · GPU · RAM · board)", vm.Sections[0].DisplayName);
            Assert.Equal("Uptime · clock", vm.Sections[^1].DisplayName);

            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            Assert.Equal("배경화면 · 테마 · 아이콘 배치 · 위젯 · 사진 위젯 · 파일 위젯 · 음악 위젯", vm.Presets[0].PartsText);
            Assert.Equal("시스템 정보 (OS · CPU · GPU · RAM · 메인보드)", vm.Sections[0].DisplayName);
            Assert.Equal("가동 시간 · 시계", vm.Sections[^1].DisplayName);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Capability_flags_follow_the_platform()
    {
        _caps = new FakeCapabilities(all: false) { SupportsWallpaper = true, SupportsMediaSessions = true };

        var vm = Create();

        Assert.True(vm.ShowWallpaperOption);
        Assert.True(vm.ShowMediaOption);
        Assert.False(vm.ShowThemeOption);
        Assert.False(vm.ShowIconsOption);
        Assert.False(vm.ShowStartupOption);
    }

    [Fact]
    public void Unsupported_parts_are_never_saved()
    {
        _caps = new FakeCapabilities(all: false);
        var vm = Create();
        Assert.True(vm.IncludeWallpaper); // 체크 상태는 그대로 켜져 있다

        vm.SaveNewCommand.Execute(null);

        var saved = Assert.Single(_store.Items.Values);
        Assert.Null(saved.Wallpaper);
        Assert.Null(saved.Theme);
        Assert.Null(saved.Icons);
        Assert.NotNull(saved.Widget);
        Assert.Equal(0, _wallpaper.Captures);
        Assert.Equal(0, _theme.Captures);
        Assert.Equal(0, _icons.Captures);
    }

    [Fact]
    public void Save_with_nothing_selected_shows_the_message()
    {
        var vm = Create();
        vm.IncludeWallpaper = vm.IncludeTheme = vm.IncludeIcons = vm.IncludeWidget = false;
        vm.IncludeImageWidget = vm.IncludeFileWidget = vm.IncludeMediaWidget = false;

        vm.SaveNewCommand.Execute(null);

        Assert.Equal("Select at least one item to save.", vm.Status);
        Assert.Empty(_store.Items);
    }

    [Fact]
    public void Save_with_only_unsupported_parts_selected_shows_the_message()
    {
        _caps = new FakeCapabilities(all: false);
        var vm = Create();
        vm.IncludeWidget = vm.IncludeImageWidget = vm.IncludeFileWidget = vm.IncludeMediaWidget = false;

        vm.SaveNewCommand.Execute(null);

        Assert.Equal("Select at least one item to save.", vm.Status);
    }

    [Fact]
    public void Preset_name_with_braces_is_shown_as_typed()
    {
        var vm = Create();
        vm.NewPresetName = "a{0}b";

        vm.SaveNewCommand.Execute(null);

        Assert.Equal("Saved 'a{0}b'", vm.Status);
        Assert.Equal("a{0}b", vm.SelectedPreset!.Name);
    }

    [Fact]
    public async Task Declined_confirm_does_not_delete()
    {
        var vm = CreateWithPreset();
        _dialogs.Confirm = false;

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Single(_store.Items);
        Assert.Single(_dialogs.Messages);
        Assert.Equal("Delete preset 'Mine'?\nIts saved wallpaper copies will be deleted too.", _dialogs.Messages[0]);
    }

    [Fact]
    public async Task Confirmed_delete_removes_the_preset()
    {
        var vm = CreateWithPreset();

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(_store.Items);
        Assert.Empty(vm.Presets);
    }

    [Fact]
    public async Task Declined_overwrite_keeps_the_preset_untouched()
    {
        var vm = CreateWithPreset();
        var before = _wallpaper.Captures;
        _dialogs.Confirm = false;

        await vm.OverwriteCommand.ExecuteAsync(null);

        Assert.Equal(before, _wallpaper.Captures);
    }

    [Fact]
    public async Task Empty_rename_keeps_the_name()
    {
        var vm = CreateWithPreset("Mine");
        _dialogs.Text = "   ";

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Equal("Mine", _store.Items.Values.Single().Name);
    }

    [Fact]
    public async Task Rename_trims_and_saves_the_new_name()
    {
        var vm = CreateWithPreset("Mine");
        _dialogs.Text = " Other ";

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Equal("Other", _store.Items.Values.Single().Name);
        Assert.Equal("Other", vm.Presets[0].Name);
        Assert.Equal("Other", vm.Preview!.Name); // 미리보기도 새 이름으로 다시 만든다
    }

    [Fact]
    public void Moving_a_section_saves_the_new_order()
    {
        var vm = Create();
        var cpu = vm.Sections.Single(s => s.Kind == WidgetSection.Cpu);
        var first = vm.Sections[0].Kind;
        vm.SelectedSection = cpu;
        var index = vm.Sections.IndexOf(cpu);

        vm.MoveSectionUpCommand.Execute(null);

        Assert.Equal(index - 1, vm.Sections.IndexOf(cpu));
        var saved = Reload().Widget.Sections;
        Assert.Equal(vm.Sections.Where(s => s.IsEnabled).Select(s => s.Kind), saved);
        Assert.NotEqual(first, saved[0]);
    }

    [Fact]
    public void Hidden_sections_are_kept_in_the_list_but_not_saved_as_enabled()
    {
        var vm = Create();
        var total = vm.Sections.Count;
        var cpu = vm.Sections.Single(s => s.Kind == WidgetSection.Cpu);

        cpu.IsEnabled = false;

        Assert.Equal(total, vm.Sections.Count);
        Assert.DoesNotContain(WidgetSection.Cpu, Reload().Widget.Sections);
        Assert.Equal(total - 1, Reload().Widget.Sections.Count);
    }

    [Fact]
    public void Dark_switch_saves_the_theme()
    {
        var vm = Create();

        vm.IsDarkMode = true;

        Assert.Equal(UiTheme.Dark, _appliedTheme);
        Assert.Equal(UiTheme.Dark, Reload().UiTheme);
    }

    [Fact]
    public void Layout_changed_elsewhere_updates_checkboxes_without_saving_again()
    {
        var vm = Create();
        Assert.True(vm.WidgetVisible);
        var raised = 0;
        _widget.LayoutChanged += (_, _) => raised++;

        _widget.Update(l => l.Visible = false); // 트레이 메뉴 등 다른 곳에서 바꾼 것

        Assert.False(vm.WidgetVisible);
        Assert.Equal(1, raised); // 체크박스가 바뀌어도 다시 저장(되돌아 Update)하지 않는다
    }

    [AvaloniaFact]
    public void Detach_unsubscribes_everything()
    {
        try
        {
            var vm = Create();
            var sectionEvents = 0;
            vm.Sections[0].PropertyChanged += (_, _) => sectionEvents++;
            var vmEvents = 0;
            vm.PropertyChanged += (_, _) => vmEvents++;
            var acquired = _media.Acquired;

            vm.Detach();
            _widget.Update(l => l.Visible = false);
            Localizer.Instance.Apply(AppLanguage.Korean);
            _media.Sessions = [new MoniMS.Core.Media.MediaSessionInfo("1", "Foobar", true, "", "")];
            _media.Raise();

            Assert.True(vm.WidgetVisible); // 위젯 변경을 더 이상 따라가지 않음
            Assert.Equal(0, sectionEvents); // 언어 변경도 더 이상 따라가지 않음
            Assert.Equal(0, vmEvents);
            Assert.Equal(AppLanguage.System, vm.SelectedLanguage.Value);
            Assert.Equal(acquired, _media.Released);
            Assert.DoesNotContain("Foobar", vm.Media.PlayersText);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Unsupported_startup_is_not_registered()
    {
        _caps = new FakeCapabilities(all: false);
        var vm = Create();

        vm.StartWithWindows = true;

        Assert.Equal(0, _startup.Calls);
    }

    [Fact]
    public void Font_choices_start_with_the_built_in_font()
    {
        var vm = Create();

        Assert.Equal([null, "Alpha", "Beta"], vm.FontChoices.Select(f => f.Family));
        Assert.Equal(["JetBrains Mono (built-in)", "Alpha", "Beta"], vm.FontChoices.Select(f => f.DisplayName));
        Assert.Null(vm.Font!.Family); // 저장된 글꼴이 없으면 내장 글꼴
    }

    [AvaloniaFact]
    public void Built_in_font_label_is_translated_and_never_saved()
    {
        try
        {
            var vm = Create();
            vm.Font = vm.FontChoices[1];
            Assert.Equal("Alpha", Reload().Widget.FontFamily);

            vm.Font = vm.FontChoices[0];
            Assert.Null(Reload().Widget.FontFamily);

            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            Assert.Equal("JetBrains Mono (기본 제공)", vm.FontChoices[0].DisplayName);
            Assert.Same(vm.FontChoices[0], vm.Font);
            vm.WidgetVisible = false; // 다른 값을 바꿔 다시 저장해도 글꼴은 비어 있다
            Assert.Null(Reload().Widget.FontFamily);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Saved_font_missing_from_the_system_is_kept()
    {
        _widget.Update(l => l.FontFamily = "Gone Font");

        var vm = Create();

        Assert.Equal("Gone Font", vm.Font!.Family);
        Assert.Contains(vm.Font, vm.FontChoices);
        vm.WidgetVisible = false;
        Assert.Equal("Gone Font", Reload().Widget.FontFamily);
    }

    [Fact]
    public void Cleared_font_selection_keeps_the_saved_font()
    {
        // 콤보 상자는 목록이 바뀌는 동안 잠깐 null을 넣을 수 있다
        var vm = Create();
        vm.Font = vm.FontChoices[1];

        vm.Font = null;
        vm.WidgetVisible = false;

        Assert.Equal("Alpha", Reload().Widget.FontFamily);
    }

    [AvaloniaFact]
    public void Null_language_from_the_view_is_ignored()
    {
        try
        {
            var vm = Create();
            vm.SelectedLanguage = vm.Languages.Single(l => l.Value == AppLanguage.Korean);

            vm.SelectedLanguage = null!; // 콤보 상자가 목록을 바꾸는 동안 넣을 수 있는 값

            Assert.Equal(AppLanguage.Korean, Localizer.Instance.Language);
            Assert.Equal("Korean", Reload().Language);

            // 다음 언어 변경 때 선택이 다시 채워진다
            Localizer.Instance.Apply(AppLanguage.English);
            Assert.Equal(AppLanguage.English, vm.SelectedLanguage.Value);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void HasPreview_follows_the_selection()
    {
        var vm = CreateWithPreset();
        Assert.True(vm.HasPreview);
        Assert.Equal(vm.SelectedPreset!.Name, vm.Preview!.Name);

        vm.NewPresetCommand.Execute(null);

        Assert.False(vm.HasPreview);
        Assert.Null(vm.Preview);
    }

    /// <summary>모든 항목이 들어 있는 프리셋 하나를 저장소에 직접 넣는다 (다른 OS에서 만든 프리셋처럼).</summary>
    private Preset SeedFullPreset()
    {
        var preset = new Preset
        {
            Name = "Seed",
            Wallpaper = new WallpaperSettings { BackgroundColor = "#123456" },
            Theme = new ThemeSettings { AppsUseLightTheme = false },
            Icons = new DesktopIconLayout { ScreenWidth = 77 },
            Widget = new WidgetLayout(),
            ImageWidget = new ImageWidgetLayout(),
            FileWidget = new FileWidgetLayout(),
            MediaWidget = new MediaWidgetLayout(),
        };
        _store.Save(preset);
        return preset;
    }

    [Fact]
    public async Task Overwrite_keeps_parts_the_platform_does_not_support()
    {
        _caps = new FakeCapabilities(all: false);
        var seeded = SeedFullPreset();
        var wallpaper = seeded.Wallpaper;
        var theme = seeded.Theme;
        var icons = seeded.Icons;
        var vm = Create();
        vm.SelectedPreset = vm.Presets.Single();

        await vm.OverwriteCommand.ExecuteAsync(null);

        Assert.Equal(0, _wallpaper.Captures);
        Assert.Equal(0, _theme.Captures);
        Assert.Equal(0, _icons.Captures);
        var saved = _store.Items[seeded.Id];
        Assert.Same(wallpaper, saved.Wallpaper);
        Assert.Same(theme, saved.Theme);
        Assert.Same(icons, saved.Icons);
        Assert.Equal("Overwrote 'Seed'", vm.Status);
    }

    [Fact]
    public async Task Overwrite_captures_everything_when_the_platform_supports_it()
    {
        var seeded = SeedFullPreset();
        var vm = Create();
        vm.SelectedPreset = vm.Presets.Single();

        await vm.OverwriteCommand.ExecuteAsync(null);

        Assert.Equal(1, _wallpaper.Captures);
        Assert.Equal(1, _theme.Captures);
        Assert.Equal(1, _icons.Captures);
        Assert.NotNull(_store.Items[seeded.Id].Wallpaper);
    }

    // ---- 최종 검토 수정 ----

    [Fact]
    public void Startup_registration_is_not_touched_when_not_installed()
    {
        _installed = false;
        var vm = Create();

        vm.StartWithWindows = !vm.StartWithWindows;

        Assert.Equal(0, _startup.Calls);
        Assert.False(vm.StartupOptionEnabled);
        Assert.True(vm.ShowStartupUnavailableHint);
    }

    [Fact]
    public void Startup_registration_is_set_when_installed()
    {
        _installed = true;
        var vm = Create();

        vm.StartWithWindows = true;

        Assert.Equal(1, _startup.Calls);
        Assert.True(_startup.IsEnabled);
        Assert.True(vm.StartupOptionEnabled);
        Assert.False(vm.ShowStartupUnavailableHint);
    }

    [Fact]
    public void Media_widget_is_left_out_when_the_platform_has_no_media_sessions()
    {
        _caps = new FakeCapabilities(all: true) { SupportsMediaSessions = false };
        var vm = Create();
        vm.NewPresetName = "Mine";

        vm.SaveNewCommand.Execute(null);

        Assert.False(vm.ShowMediaOption);
        Assert.False(vm.Media.IsSupported);
        Assert.Null(_store.Items.Values.Single().MediaWidget);
        Assert.NotNull(_store.Items.Values.Single().Widget);
    }

    [Fact]
    public void Media_widget_is_saved_when_supported()
    {
        var vm = Create();

        vm.SaveNewCommand.Execute(null);

        Assert.True(vm.Media.IsSupported);
        Assert.NotNull(_store.Items.Values.Single().MediaWidget);
    }

    [Fact]
    public async Task Overwrite_keeps_the_error_when_capture_fails()
    {
        var vm = CreateWithPreset("Mine");
        _store.SaveError = new InvalidOperationException("boom");
        vm.SelectedPreset = vm.Presets.Single();

        await vm.OverwriteCommand.ExecuteAsync(null);

        Assert.Equal("Error: boom", vm.Status);
    }
}

