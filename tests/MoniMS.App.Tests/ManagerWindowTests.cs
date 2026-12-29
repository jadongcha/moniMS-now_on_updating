using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.App.Imaging;
using MoniMS.App.Services;
using MoniMS.App.ViewModels;
using MoniMS.App.Views;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.App.Tests;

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
    private ImageLoader _loader = TestLoaders.Create();
    private bool _installed = true;

    public ManagerWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        _store = new MemoryPresetStore(Path.Combine(_dir, "presets"));
        _widget = TestControllers.Info(_settings);
        _mediaWidget = TestControllers.Media(_settings);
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
        var image = TestControllers.Image(_settings, new ImageStore(Path.Combine(_dir, "images")));
        var files = TestControllers.Files(_settings);
        var service = new PresetService(_store, new FakeWallpaper(), _theme, new FakeIcons(), _widget, NullLogger<PresetService>.Instance,
            image, files, _mediaWidget);
        return new ManagerViewModel(
            service, _widget, new PresetApplier(service, _settings, new FakeNotifier(), NullLogger<PresetApplier>.Instance), _settings,
            new UpdateService(NullLogger<UpdateService>.Instance),
            new ImageWidgetViewModel(image, _dialogs, TestLoaders.Create(), 1920),
            _theme,
            new FileWidgetSettingsViewModel(files, _dialogs),
            new MediaWidgetSettingsViewModel(_mediaWidget, _media, _theme),
            new FakeStartup(), _dialogs, _caps, _ => { }, _loader, () => new PreviewScreen(0, 0, 0),
            systemFonts: ["Alpha", "Beta"], startupRegistrationAllowed: _installed);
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
        TestLanguage.Apply(language);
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
            TestLanguage.Apply(AppLanguage.English);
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
            TestLanguage.Apply(AppLanguage.English);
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
    public void Startup_checkbox_is_disabled_with_a_hint_when_not_installed()
    {
        _installed = false;
        var window = Open(CreateViewModel());
        SelectTab(window, GeneralTab);

        Assert.True(Shown(Named<CheckBox>(window, "StartupBox")));
        Assert.False(Named<CheckBox>(window, "StartupBox").IsEnabled);
        Assert.True(Shown(Named<TextBlock>(window, "StartupHint")));
    }

    [AvaloniaFact]
    public void Startup_checkbox_is_enabled_without_hint_when_installed()
    {
        var window = Open(CreateViewModel());
        SelectTab(window, GeneralTab);

        Assert.True(Named<CheckBox>(window, "StartupBox").IsEnabled);
        Assert.False(Shown(Named<TextBlock>(window, "StartupHint")));
    }

    [AvaloniaFact]
    public void Media_options_are_hidden_or_disabled_when_unsupported()
    {
        _caps = new FakeCapabilities(all: true) { SupportsMediaSessions = false };
        var window = Open(CreateViewModel());

        Assert.False(Shown(Named<CheckBox>(window, "IncludeMediaBox")));
        SelectTab(window, MediaTab);
        Assert.False(Named<CheckBox>(window, "MediaShowBox").IsEnabled);
        Assert.False(Named<CheckBox>(window, "MediaMoveBox").IsEnabled);
    }

    [AvaloniaFact]
    public void Media_options_are_available_when_supported()
    {
        var window = Open(CreateViewModel());

        Assert.True(Shown(Named<CheckBox>(window, "IncludeMediaBox")));
        SelectTab(window, MediaTab);
        Assert.True(Named<CheckBox>(window, "MediaShowBox").IsEnabled);
        Assert.True(Named<CheckBox>(window, "MediaMoveBox").IsEnabled);
    }

    [AvaloniaFact]
    public void Dialogs_open_without_binding_errors_in_both_languages()
    {
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            foreach (var language in new[] { AppLanguage.English, AppLanguage.Korean })
            {
                TestLanguage.Apply(language);
                var confirm = new ConfirmDialog("Delete 'Mine'?", warning: true);
                var input = new InputDialog("Rename", "New name:", "Mine");
                foreach (var dialog in new Window[] { confirm, input })
                {
                    dialog.Show();
                    Settle(dialog);
                    var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")
                        .Append(dialog.Title ?? "");
                    Assert.DoesNotContain(texts, t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^[A-Z][A-Za-z]+(\.[A-Z][A-Za-z]+)+$"));
                    var buttons = dialog.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).ToList();
                    Assert.All(buttons, c => Assert.False(string.IsNullOrEmpty(c)));
                    dialog.Close();
                }
                Assert.Equal(language == AppLanguage.Korean ? "예" : "Yes",
                    new ConfirmDialog("x", false).FindControl<Button>("YesButton")!.Content);
            }
            Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors));
        }
        finally
        {
            Logger.Sink = previous;
            TestLanguage.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Selecting_a_preset_shows_the_preview_instead_of_save_form()
    {
        var vm = CreateViewModel();
        vm.NewPresetName = "Mine";
        vm.SaveNewCommand.Execute(null); // 저장하면 새 프리셋이 선택된다
        var window = Open(vm);

        Assert.True(Shown(Named<Control>(window, "PresetPreview")));
        Assert.False(Shown(Named<Control>(window, "SaveForm")));
        Assert.Equal("Mine", Named<TextBlock>(window, "PreviewName").Text);
        Assert.Equal("Mine", vm.Preview!.Name);
        // 요약 표: 줄마다 라벨과 값
        var texts = PreviewTexts(window);
        Assert.All(vm.Preview.Rows, r => Assert.Contains(r.Label, texts));
        Assert.Contains(vm.Preview.Rows.Single(r => r.Label == "Saved").Value, texts);

        vm.NewPresetCommand.Execute(null);
        Settle(window);

        Assert.Null(vm.Preview);
        Assert.False(Shown(Named<Control>(window, "PresetPreview")));
        Assert.True(Shown(Named<Control>(window, "SaveForm")));
    }

    private static List<string?> PreviewTexts(Window window) =>
        Named<Control>(window, "PresetPreview").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

    /// <summary>프리셋 폴더에 파일을 두고 저장소에 직접 넣는다 (캡처를 거치지 않는다).</summary>
    private void AddPreset(string name, Action<Preset, string>? fill = null)
    {
        var preset = new Preset { Name = name };
        fill?.Invoke(preset, _store.GetPresetDirectory(preset.Id));
        _store.Items[preset.Id] = preset;
    }

    private static void WithWallpaper(Preset p, string file) =>
        p.Wallpaper = new WallpaperSettings
        {
            Monitors = [new MonitorWallpaper { Index = 0, Width = 1920, Height = 1080, ImageFile = file }],
        };

    private static void Select(ManagerViewModel vm, string name) => vm.SelectedPreset = vm.Presets.Single(p => p.Name == name);

    [AvaloniaFact]
    public void Selecting_a_preset_renders_the_preview()
    {
        // 사진 파일이 지워지고 위치가 NaN인 사진 위젯 + 나머지 위젯·아이콘·테마도 모두 그린다 (Review Focus 5)
        using var images = new TestImages();
        AddPreset("Full", (p, dir) =>
        {
            File.Copy(images.Png(64, 36, SkiaSharp.SKColors.Teal), Path.Combine(dir, "w.png"));
            WithWallpaper(p, "w.png");
            p.Theme = new ThemeSettings { AccentColor = "#FF8800" };
            p.Icons = new DesktopIconLayout
            {
                ScreenWidth = 1920, ScreenHeight = 1080, Icons = [new IconPosition { Name = "Recycle Bin", X = 10, Y = 10 }],
            };
            p.Widget = new WidgetLayout();
            p.ImageWidget = new ImageWidgetLayout { ImagePath = "gone.png", ImageName = "gone.png", Width = 300, Height = 200 };
            p.FileWidget = new FileWidgetLayout { Folders = [Path.Combine(dir, "docs")] };
            p.MediaWidget = new MediaWidgetLayout { Visible = true };
        });
        var vm = CreateViewModel();
        var window = Open(vm);

        Select(vm, "Full");
        Settle(window);
        using var frame = window.CaptureRenderedFrame();

        Assert.NotNull(frame);
        var preview = vm.Preview!;
        Assert.Equal("gone.png · 300×200 · image missing", preview.Rows.Single(r => r.Label == "Image").Value);
        Assert.False(preview.HasImage);
        Assert.True(preview.HasWidget && preview.HasFiles && preview.HasMedia);
        Assert.Single(preview.Icons);
        // 아이콘 칸은 Canvas 위 저장된 위치에 놓인다 (ContentPresenter의 Canvas.Left/Top 바인딩)
        var icon = Named<Control>(window, "PresetPreview").GetVisualDescendants().OfType<ContentPresenter>()
            .Single(c => c.Content is PreviewIcon);
        Assert.Equal(10, Canvas.GetLeft(icon));
        Assert.Equal(10, Canvas.GetTop(icon));
        Assert.Equal("Recycle Bin", ToolTip.GetTip(icon.GetVisualDescendants().OfType<Border>().First()));
        var texts = PreviewTexts(window);
        Assert.Contains("WIDGET", texts);
        Assert.Contains("FILES", texts);
        Assert.Contains("MEDIA", texts);
        Assert.Contains("#FF8800", texts);
        Assert.Contains("Accent", texts);
    }

    [AvaloniaFact]
    public async Task Changing_selection_replaces_the_preview()
    {
        // A의 배경화면은 SkiaSharp가 못 읽는 파일이라 대체 디코더로 간다. 디코더 문을 열 때까지 A는 끝나지 않는다.
        using var images = new TestImages();
        using var decoder = new GatedFallbackDecoder();
        _loader = new ImageLoader(decoder, NullLogger<ImageLoader>.Instance);
        AddPreset("A", (p, dir) =>
        {
            File.WriteAllBytes(Path.Combine(dir, "a.bin"), [1, 2, 3, 4]);
            WithWallpaper(p, "a.bin");
        });
        AddPreset("B", (p, dir) =>
        {
            File.Copy(images.Png(8, 4, SkiaSharp.SKColors.Red), Path.Combine(dir, "b.png"));
            WithWallpaper(p, "b.png");
        });
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            Select(vm, "A");
            var a = vm.Preview!;
            Select(vm, "B");
            var b = vm.Preview!;
            await b.LoadImagesAsync();
            Assert.Equal(new PixelSize(8, 4), b.WallpaperImage!.PixelSize);
            Assert.Null(a.WallpaperImage); // A는 아직 읽는 중

            decoder.Gate.Set();
            await a.LoadImagesAsync();
            Settle(window);

            Assert.NotNull(a.WallpaperImage); // A도 끝났지만
            Assert.Same(b, vm.Preview); // 지금 미리보기는 B 그대로
            Assert.Equal("B", vm.Preview!.Name);
            Assert.Equal(new PixelSize(8, 4), vm.Preview.WallpaperImage!.PixelSize);
            Assert.Equal("B", Named<TextBlock>(window, "PreviewName").Text);
        }
        finally
        {
            decoder.Gate.Set();
        }
    }

    [AvaloniaFact]
    public async Task Renaming_keeps_the_preview_until_the_new_one_is_ready()
    {
        // 목록을 다시 읽을 때 미리보기가 사라졌다가(목록이 선택을 지움) 빈 그림으로 다시 그려지면 깜박인다
        using var images = new TestImages();
        AddPreset("A", (p, dir) =>
        {
            File.Copy(images.Png(8, 4, SkiaSharp.SKColors.Red), Path.Combine(dir, "a.png"));
            WithWallpaper(p, "a.png");
        });
        var vm = CreateViewModel();
        var window = Open(vm);
        Select(vm, "A");
        await vm.Preview!.LoadImagesAsync();
        var shown = new List<PresetPreviewViewModel?>();
        var readyWhenShown = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ManagerViewModel.Preview))
                return;
            shown.Add(vm.Preview);
            readyWhenShown.Add(vm.Preview?.WallpaperImage is not null);
        };

        _dialogs.Text = "A2";
        await vm.RenameCommand.ExecuteAsync(null);
        await vm.PreviewReady;
        Settle(window);

        Assert.DoesNotContain(null, shown);
        Assert.Single(shown);
        Assert.All(readyWhenShown, Assert.True);
        Assert.Equal("A2", vm.Preview!.Name);
        Assert.Equal("A2", Named<TextBlock>(window, "PreviewName").Text);
    }

    [AvaloniaFact]
    public void Language_change_rebuilds_the_preview()
    {
        AddPreset("Mine", (p, _) => WithWallpaper(p, "none.png"));
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            Select(vm, "Mine");
            Settle(window);
            Assert.Equal("Wallpaper", vm.Preview!.Rows[0].Label);
            var before = vm.Preview;

            UseLanguage(window, AppLanguage.Korean);

            Assert.NotSame(before, vm.Preview);
            Assert.Equal("배경화면", vm.Preview!.Rows[0].Label);
            Assert.EndsWith("사진 없음", vm.Preview.Rows[0].Value);
            Assert.Equal("Mine", vm.SelectedPreset!.Name);
            Assert.Contains("배경화면", PreviewTexts(window));
        }
        finally
        {
            TestLanguage.Apply(AppLanguage.English);
        }
    }

    [Fact]
    public void Preview_screen_without_screens_is_unknown()
    {
        Assert.Equal(new PreviewScreen(0, 0, 0), ManagerWindow.PreviewScreenOf(null));
        Assert.Equal(new PreviewScreen(0, 0, 0), ManagerWindow.PreviewScreenOf<PreviewScreen>(null, [], s => s));
        Assert.Equal(new PreviewScreen(0, 0, 0), ManagerWindow.PreviewScreenOf<PreviewScreen>(null, null, s => s));
    }

    [Fact]
    public void Preview_screen_uses_the_primary_then_the_first_screen()
    {
        // Avalonia Screen은 테스트에서 만들 수 없어서 화면 자리에 PreviewScreen을 넣는다
        var first = new PreviewScreen(2560, 1440, 1.5);
        var primary = new PreviewScreen(1920, 1080, 1);

        Assert.Same(primary, ManagerWindow.PreviewScreenOf(primary, [first, primary], s => s));
        // 리눅스 일부 환경은 주 화면을 알려 주지 않는다 → 첫 화면
        Assert.Same(first, ManagerWindow.PreviewScreenOf<PreviewScreen>(null, [first, primary], s => s));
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
            TestLanguage.Apply(AppLanguage.English);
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
            TestLanguage.Apply(AppLanguage.English);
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
            TestLanguage.Apply(AppLanguage.Korean);

            Assert.Equal(released + 1, _media.Released);
            Assert.Equal("System", vm.Languages[0].DisplayName); // 언어 변경을 더 이상 따라가지 않는다
        }
        finally
        {
            TestLanguage.Apply(AppLanguage.English);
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
            TestLanguage.Apply(AppLanguage.English);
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

    // ---- WPF 설정 창과 모양 맞추기 (Task 8a) ----

    private const int InfoTab = 1;
    private const int ImageTab = 2;
    private const int FileTab = 3;

    private static IBrush? Resource(Window window, string key) =>
        Application.Current!.TryGetResource(key, window.ActualThemeVariant, out var value) ? value as IBrush : null;

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    [AvaloniaTheory]
    [InlineData(InfoTab)]
    [InlineData(MediaTab)]
    public void Color_picker_button_uses_our_template_at_240_by_32(int tab)
    {
        var window = Open(CreateViewModel());
        SelectTab(window, tab);
        var picker = window.GetVisualDescendants().OfType<ColorPickerView>().Single(Shown);
        var button = picker.FindControl<ToggleButton>("ColorButton")!;

        var border = button.GetVisualDescendants().OfType<Border>().SingleOrDefault(b => b.Name == "Bd");

        Assert.NotNull(border);
        Assert.Equal(240, button.Bounds.Width);
        Assert.Equal(32, button.Bounds.Height);
        Assert.Equal(new CornerRadius(6), border!.CornerRadius);
        Assert.Equal(ColorOf(Resource(window, "StrokeBrush")), ColorOf(border.BorderBrush));
        Assert.Equal(ColorOf(Resource(window, "InputBrush")), ColorOf(border.Background));
    }

    [AvaloniaFact]
    public void Card_headings_are_accent_but_check_boxes_stay_text_colored()
    {
        var window = Open(CreateViewModel());
        SelectTab(window, InfoTab);
        var accent = ColorOf(Resource(window, "AccentBrush"));
        var text = ColorOf(Resource(window, "TextBrush"));

        var heading = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Display" && Shown(t));
        var checkBox = window.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content as string == "Show widget" && Shown(c));

        Assert.Equal(accent, ColorOf(heading.Foreground));
        // 체크박스 글자는 탭의 강조색을 물려받지 않고 TextBrush다 (Fluent의 상태별 글자색에도 밀리지 않는다)
        var checkText = checkBox.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Show widget");
        Assert.Equal(text, ColorOf(checkText.Foreground));
        // 탭 밖의 머리글은 그대로다
        var title = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "MoniMS");
        Assert.Equal(text, ColorOf(title.Foreground));
    }

    [AvaloniaFact]
    public void Sliders_are_thin_wpf_style_and_image_settings_card_has_no_scroll_bar()
    {
        var window = Open(CreateViewModel());
        SelectTab(window, ImageTab);

        var sliders = window.GetVisualDescendants().OfType<Slider>().Where(Shown).ToList();
        Assert.NotEmpty(sliders);
        Assert.All(sliders, s => Assert.True(s.Bounds.Height <= 24, $"slider height {s.Bounds.Height}"));
        // 오른쪽 카드(표시 / 크기 / 모양)의 세로 스크롤바는 필요 없다
        var cards = window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card") && Shown(b)).ToList();
        var right = cards[1].GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.Equal(ScrollBarVisibility.Auto, right.VerticalScrollBarVisibility);
        Assert.Equal(0, right.Extent.Height - right.Viewport.Height, 0.5);
    }

    [AvaloniaFact]
    public void Window_client_size_makes_the_outer_size_820_by_600_on_windows()
    {
        var window = Open(CreateViewModel());

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(806, window.Width);
            Assert.Equal(564, window.Height);
        }
        else
        {
            Assert.Equal(820, window.Width);
            Assert.Equal(600, window.Height);
        }
    }

    [AvaloniaTheory]
    [InlineData(InfoTab, "StyleBox")]
    [InlineData(FileTab, "FileStyleBox")]
    [InlineData(MediaTab, "MediaStyleBox")]
    public void Widget_style_names_are_translated_and_the_choice_survives(int tab, string boxName)
    {
        _widget.Update(l => l.Style = WidgetStyle.Light);
        _settings.Current.FileWidget.Style = WidgetStyle.Light;
        _settings.Current.MediaWidget.Style = WidgetStyle.Light;
        var vm = CreateViewModel();
        var window = Open(vm);
        try
        {
            SelectTab(window, tab);
            var box = Named<ComboBox>(window, boxName);
            string Shown() => box.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "Selected")
                .GetVisualDescendants().OfType<TextBlock>().Single().Text!;
            Assert.Equal("Light", Shown());

            UseLanguage(window, AppLanguage.Korean);

            Assert.Equal("라이트", Shown());
            Assert.Equal(WidgetStyle.Light, tab == InfoTab ? vm.Style : tab == FileTab ? vm.Files.Style : vm.Media.Style);
            Assert.Equal(WidgetStyle.Light, _settings.Current.Widget.Style);
            Assert.Equal(WidgetStyle.Light, _settings.Current.FileWidget.Style);
            Assert.Equal(WidgetStyle.Light, _settings.Current.MediaWidget.Style);
        }
        finally
        {
            TestLanguage.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void Tab_automation_names_are_the_headers_and_follow_the_language()
    {
        var window = Open(CreateViewModel());
        try
        {
            string[] Names() => Tabs(window).Items.OfType<TabItem>().Select(t => AutomationProperties.GetName(t) ?? "").ToArray();
            Assert.Equal(["Presets", "Info widget", "Image widget", "File widget", "Media widget", "General"], Names());

            UseLanguage(window, AppLanguage.Korean);

            Assert.Equal(["프리셋", "정보 위젯", "사진 위젯", "파일 위젯", "음악 위젯", "일반"], Names());
        }
        finally
        {
            TestLanguage.Apply(AppLanguage.English);
        }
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
