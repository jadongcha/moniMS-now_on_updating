using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>설정 창 화면. 화면 없이 창을 띄워 바인딩과 표시 여부를 확인한다.</summary>
public sealed class ManagerWindowTests : IDisposable
{
    private const int PresetsTab = 0;
    private const int MediaTab = 4;
    private const int GeneralTab = 5;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-win-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _settings;
    private readonly MemoryPresetStore _store;
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeMedia _media = new();
    private readonly FakeTheme _theme = new();
    private readonly InfoWidgetController _widget;
    private readonly MediaWidgetController _mediaWidget;
    private readonly List<ManagerWindow> _windows = [];
    private FakeCapabilities _caps = new();

    public ManagerWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        _store = new MemoryPresetStore(Path.Combine(_dir, "presets"));
        _widget = new InfoWidgetController(_settings, NullLogger<InfoWidgetController>.Instance);
        _mediaWidget = new MediaWidgetController(_settings, NullLogger<MediaWidgetController>.Instance);
    }

    public void Dispose()
    {
        // 창을 닫으면 view model이 전역 구독을 푼다
        foreach (var window in _windows)
            window.Close();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private ManagerViewModel CreateViewModel()
    {
        var image = new ImageWidgetController(_settings, new ImageStore(Path.Combine(_dir, "images")), NullLogger<ImageWidgetController>.Instance);
        var files = new FileWidgetController(_settings, NullLogger<FileWidgetController>.Instance);
        var service = new PresetService(_store, new FakeWallpaper(), _theme, new FakeIcons(), _widget, NullLogger<PresetService>.Instance,
            image, files, _mediaWidget);
        return new ManagerViewModel(
            service, _widget, new PresetApplier(service, _settings, NullLogger<PresetApplier>.Instance), _settings,
            new UpdateService(NullLogger<UpdateService>.Instance),
            new ImageWidgetViewModel(image, _dialogs, 1920),
            _theme,
            new FileWidgetSettingsViewModel(files, _dialogs),
            new MediaWidgetSettingsViewModel(_mediaWidget, _media, _theme),
            new FakeStartup(), _dialogs, _caps, _ => { }, systemFonts: ["Alpha", "Beta"]);
    }

    private ManagerWindow Open(ManagerViewModel vm)
    {
        var window = new ManagerWindow { DataContext = vm };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static TabControl Tabs(Window window) => window.GetVisualDescendants().OfType<TabControl>().Single();

    private static void SelectTab(Window window, int index)
    {
        Tabs(window).SelectedIndex = index;
        Settle(window);
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.FindControl<T>(name) ?? throw new InvalidOperationException($"{name} not found");

    /// <summary>화면에 실제로 보이는지 (자신과 조상이 모두 IsVisible).</summary>
    private static bool Shown(Control control) => control.IsEffectivelyVisible && TopLevel.GetTopLevel(control) is not null;

    private static void UseLanguage(Window window, AppLanguage language)
    {
        Localizer.Instance.Apply(language);
        Settle(window);
    }

    [AvaloniaFact]
    public void Window_opens_with_six_tabs_in_order()
    {
        var window = Open(CreateViewModel());

        var headers = Tabs(window).Items.OfType<TabItem>().Select(t => t.Header as string);

        Assert.Equal(["Presets", "Info widget", "Image widget", "File widget", "Media widget", "General"], headers);
        Assert.Equal(PresetsTab, Tabs(window).SelectedIndex);
    }

    [AvaloniaFact]
    public void Switching_language_updates_open_tabs_and_keeps_the_selected_tab()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            SelectTab(window, GeneralTab);
            var languageBox = Named<ComboBox>(window, "LanguageBox");

            // 사용자가 콤보 상자에서 한국어를 고른 것처럼
            languageBox.SelectedItem = vm.Languages.Single(l => l.Value == AppLanguage.Korean);
            Settle(window);

            Assert.Equal(AppLanguage.Korean, Localizer.Instance.Language);
            Assert.Equal(GeneralTab, Tabs(window).SelectedIndex);
            Assert.Equal(["프리셋", "정보 위젯", "사진 위젯", "파일 위젯", "음악 위젯", "일반"],
                Tabs(window).Items.OfType<TabItem>().Select(t => t.Header as string));
            // 목록이 새로 바뀌어도 콤보 상자는 고른 언어를 그대로 보여 준다
            Assert.Equal(AppLanguage.Korean, Assert.IsType<LanguageOption>(languageBox.SelectedItem).Value);
            Assert.Equal(AppLanguage.Korean, vm.SelectedLanguage.Value);
            Assert.Equal("Korean", _settings.Current.Language);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Typed_preset_name_survives_a_language_change()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            var name = Named<TextBox>(window, "PresetNameBox");
            name.Text = "typing";
            Settle(window);
            Assert.Equal("typing", vm.NewPresetName);

            UseLanguage(window, AppLanguage.Korean);

            Assert.Equal("typing", name.Text);
            Assert.Equal("typing", vm.NewPresetName);
            Assert.Equal(PresetsTab, Tabs(window).SelectedIndex);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Unsupported_options_are_hidden()
    {
        _caps = new FakeCapabilities(all: false);
        var window = Open(CreateViewModel());

        Assert.False(Shown(Named<CheckBox>(window, "IncludeWallpaperBox")));
        Assert.False(Shown(Named<CheckBox>(window, "IncludeThemeBox")));
        Assert.False(Shown(Named<CheckBox>(window, "IncludeIconsBox")));
        Assert.False(Shown(Named<Border>(window, "IconWarning")));
        Assert.True(Shown(Named<CheckBox>(window, "IncludeWidgetBox")));
        SelectTab(window, GeneralTab);
        Assert.False(Shown(Named<CheckBox>(window, "StartupBox")));
        Assert.True(Shown(Named<ComboBox>(window, "LanguageBox")));
    }

    [AvaloniaFact]
    public void Supported_options_are_shown()
    {
        var window = Open(CreateViewModel());

        Assert.True(Shown(Named<CheckBox>(window, "IncludeWallpaperBox")));
        Assert.True(Shown(Named<CheckBox>(window, "IncludeThemeBox")));
        Assert.True(Shown(Named<CheckBox>(window, "IncludeIconsBox")));
        Assert.True(Shown(Named<Border>(window, "IconWarning")));
        SelectTab(window, GeneralTab);
        Assert.True(Shown(Named<CheckBox>(window, "StartupBox")));
    }

    [AvaloniaFact]
    public void Selecting_a_preset_shows_summary_instead_of_save_form()
    {
        var vm = CreateViewModel();
        vm.NewPresetName = "Mine";
        vm.SaveNewCommand.Execute(null); // 저장하면 새 프리셋이 선택된다
        var window = Open(vm);

        Assert.True(Shown(Named<Control>(window, "PresetSummary")));
        Assert.False(Shown(Named<Control>(window, "SaveForm")));
        Assert.Equal("Mine", Named<TextBlock>(window, "SummaryName").Text);
        Assert.Equal(vm.Presets[0].PartsText, Named<TextBlock>(window, "SummaryParts").Text);

        vm.NewPresetCommand.Execute(null);
        Settle(window);

        Assert.False(Shown(Named<Control>(window, "PresetSummary")));
        Assert.True(Shown(Named<Control>(window, "SaveForm")));
    }

    [AvaloniaFact]
    public async Task Double_click_on_a_preset_applies_it()
    {
        var vm = CreateViewModel();
        vm.NewPresetName = "Mine";
        vm.SaveNewCommand.Execute(null);
        var window = Open(vm);
        var list = Named<ListBox>(window, "PresetList");
        var item = list.GetVisualDescendants().OfType<ListBoxItem>().Single();

        item.RaiseEvent(DoubleTap(item));
        Assert.NotNull(vm.ApplyCommand.ExecutionTask);
        await vm.ApplyCommand.ExecutionTask!;

        Assert.Equal("Applied 'Mine'", vm.Status);
        Assert.Equal(vm.Presets[0].Preset.Id, _settings.Current.LastAppliedPresetId);
    }

    [AvaloniaFact]
    public void Double_click_on_empty_list_space_does_nothing()
    {
        var vm = CreateViewModel();
        vm.NewPresetName = "Mine";
        vm.SaveNewCommand.Execute(null);
        var window = Open(vm);
        var list = Named<ListBox>(window, "PresetList");

        list.RaiseEvent(DoubleTap(list));

        Assert.Null(vm.ApplyCommand.ExecutionTask);
    }

    [AvaloniaFact]
    public void Volume_target_keeps_its_selection_after_a_language_change()
    {
        _mediaWidget.Update(l => l.VolumeTarget = MediaVolumeTarget.System);
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            SelectTab(window, MediaTab);
            var box = Named<ComboBox>(window, "VolumeTargetBox");
            Assert.Equal(1, box.SelectedIndex);

            UseLanguage(window, AppLanguage.Korean);

            Assert.Equal(1, box.SelectedIndex);
            Assert.Equal("Windows 음량", box.SelectedItem);
            Assert.Equal(1, vm.Media.VolumeTargetIndex);
            Assert.Equal(MediaVolumeTarget.System, _settings.Current.MediaWidget.VolumeTarget);
            Assert.Equal(MediaTab, Tabs(window).SelectedIndex);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Built_in_font_label_follows_the_language_and_is_never_saved()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            SelectTab(window, 1);
            var box = Named<ComboBox>(window, "FontBox");
            Assert.Null(Assert.IsType<FontChoice>(box.SelectedItem).Family);
            Assert.Contains(box.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "JetBrains Mono (built-in)");

            UseLanguage(window, AppLanguage.Korean);

            Assert.Null(Assert.IsType<FontChoice>(box.SelectedItem).Family);
            Assert.Contains(box.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "JetBrains Mono (기본 제공)");
            Assert.Null(_settings.Current.Widget.FontFamily);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Graph_color_picker_opens_and_saves_the_picked_color()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        SelectTab(window, 1);
        var picker = window.GetVisualDescendants().OfType<ColorPickerView>().First();
        Assert.Same(vm.GraphColor, picker.DataContext);
        var button = picker.FindControl<ToggleButton>("ColorButton")!;

        button.IsChecked = true;
        Settle(window);
        Assert.True(vm.GraphColor.IsOpen);

        var swatches = picker.FindControl<ListBox>("Swatches")!;
        swatches.SelectedIndex = 0;
        Settle(window);

        Assert.False(vm.GraphColor.IsOpen);
        Assert.False(button.IsChecked);
        Assert.Equal(vm.GraphColor.ColorSwatches[0].Hex, _settings.Current.Widget.AccentColor);
    }

    [AvaloniaFact]
    public void Closing_the_window_detaches_the_view_model()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        var released = _media.Released;
        try
        {
            window.Close();
            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal(released + 1, _media.Released);
            Assert.Equal("System", vm.Languages[0].DisplayName); // 언어 변경을 더 이상 따라가지 않는다
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Every_tab_shows_without_binding_errors_in_both_languages()
    {
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        var vm = CreateViewModel();
        vm.NewPresetName = "Mine";
        vm.SaveNewCommand.Execute(null); // 요약 쪽 바인딩도 확인한다
        var window = Open(vm);
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
            {
                UseLanguage(window, language);
                for (var i = 0; i < 6; i++)
                {
                    SelectTab(window, i);
                    // 리소스 키가 없으면 Localizer는 키 자체를 돌려준다 ("Tab.General" 같은 글자가 보이면 안 된다)
                    var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "");
                    Assert.DoesNotContain(texts, t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^[A-Z][A-Za-z]+(\.[A-Z][A-Za-z]+)+$"));
                }
            }
            vm.NewPresetCommand.Execute(null);
            SelectTab(window, PresetsTab);

            Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors));
        }
        finally
        {
            Logger.Sink = previous;
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Empty_preset_list_shows_the_hint()
    {
        var vm = CreateViewModel();
        var window = Open(vm);
        var hint = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Text == "No presets yet.\nSave your current desktop on the right.");
        Assert.True(Shown(hint));

        vm.SaveNewCommand.Execute(null);
        Settle(window);

        Assert.False(Shown(hint));
    }

    /// <summary>바인딩 경고·오류를 모은다 (경로 오타, 형 변환 실패 등).</summary>
    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
        {
            if (IsEnabled(level, area))
                Errors.Add(messageTemplate);
        }

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                Errors.Add(messageTemplate + " | " + string.Join(" | ", propertyValues));
        }
    }

    /// <summary>두 번 누름 이벤트 (화면 없는 테스트에서 클릭 간격 판정에 기대지 않으려고 직접 만든다).</summary>
    private static TappedEventArgs DoubleTap(Control source)
    {
        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        var root = TopLevel.GetTopLevel(source)!;
        var args = new PointerEventArgs(InputElement.PointerReleasedEvent, source, pointer, root, default, 0,
            new PointerPointProperties(), KeyModifiers.None);
        return new TappedEventArgs(InputElement.DoubleTappedEvent, args);
    }
}
