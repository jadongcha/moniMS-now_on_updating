using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoniMS.App.Imaging;
using MoniMS.App.Services;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.App.ViewModels;

public sealed partial class PresetItemViewModel : ObservableObject
{
    public PresetItemViewModel(Preset preset, bool isActive)
    {
        Preset = preset;
        IsActive = isActive;
    }

    public Preset Preset { get; }
    public string Name => Preset.Name;
    public bool IsActive { get; }

    public string PartsText
    {
        get
        {
            var loc = Localizer.Instance;
            var parts = new List<string>();
            if (Preset.Wallpaper is not null) parts.Add(loc["Preset.Part.Wallpaper"]);
            if (Preset.Theme is not null) parts.Add(loc["Preset.Part.Theme"]);
            if (Preset.Icons is not null) parts.Add(loc["Preset.Part.IconLayout"]);
            if (Preset.Widget is not null) parts.Add(loc["Preset.Part.Widget"]);
            if (Preset.ImageWidget is not null) parts.Add(loc["Preset.Part.ImageWidget"]);
            if (Preset.FileWidget is not null) parts.Add(loc["Preset.Part.FileWidget"]);
            if (Preset.MediaWidget is not null) parts.Add(loc["Preset.Part.MediaWidget"]);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>짧은 날짜: 올해면 "10-07 19:51", 작년 이전이면 "25-10-07".</summary>
    public string UpdatedText => Preset.UpdatedAt.Year == DateTimeOffset.Now.Year
        ? Preset.UpdatedAt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture)
        : Preset.UpdatedAt.ToString("yy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>언어가 바뀌었을 때 문구를 다시 읽게 한다.</summary>
    public void RefreshLanguage() => OnPropertyChanged(nameof(PartsText));
}

public sealed partial class SectionToggleViewModel(WidgetSection kind, bool isEnabled) : ObservableObject
{
    public WidgetSection Kind { get; } = kind;

    /// <summary>현재 언어의 구역 이름 (리소스 키 Section.종류).</summary>
    public string DisplayName => Localizer.Instance["Section." + Kind];

    [ObservableProperty] private bool _isEnabled = isEnabled;

    /// <summary>언어가 바뀌었을 때 문구를 다시 읽게 한다.</summary>
    public void RefreshLanguage() => OnPropertyChanged(nameof(DisplayName));
}

/// <summary>
/// 글꼴 목록의 한 칸. 내장 글꼴은 <see cref="Family"/>가 null이고 이름은 리소스(Font.BuiltIn)에서 읽어 번역된다.
/// 그래서 언어를 바꿔도 표시 이름이 글꼴 이름으로 저장되지 않는다.
/// </summary>
public sealed partial class FontChoice(string? family) : ObservableObject
{
    /// <summary>저장할 글꼴 이름. null = 내장 글꼴 (JetBrains Mono).</summary>
    public string? Family { get; } = family;

    public string DisplayName => Family ?? Localizer.Instance["Font.BuiltIn"];

    /// <summary>콤보 상자의 글자 검색이 표시 이름으로 찾게 한다.</summary>
    public override string ToString() => DisplayName;

    /// <summary>언어가 바뀌었을 때 문구를 다시 읽게 한다.</summary>
    public void RefreshLanguage() => OnPropertyChanged(nameof(DisplayName));
}

/// <summary>언어 선택 목록의 한 칸. 표시 이름은 항상 그 언어로 쓴다 (System만 지금 언어의 "시스템/System").</summary>
public sealed record LanguageOption(AppLanguage Value, string DisplayName);

public sealed partial class ManagerViewModel : ObservableObject
{
    private readonly PresetService _presets;
    private readonly InfoWidgetController _widget;
    private readonly PresetApplier _applier;
    private readonly ISettingsStore _settings;
    private readonly IStartupRegistration _startup;
    private readonly IDialogService _dialogs;
    private readonly IPlatformCapabilities _capabilities;
    private readonly Action<UiTheme> _applyTheme;
    private readonly ImageLoader _imageLoader;
    private readonly Func<PreviewScreen> _previewScreen;
    private bool _loadingWidget;
    private bool _syncingLanguage;
    private bool _updateStatusIdle = true;

    private readonly UpdateService _updates;
    private Velopack.UpdateInfo? _pendingUpdate;

    /// <param name="applyTheme">밝게/어둡게를 앱에 적용하는 동작 (앱에서는 <see cref="AppTheme.Apply"/>).</param>
    /// <param name="imageLoader">프리셋 미리보기의 배경화면·사진 축소본을 읽는다.</param>
    /// <param name="previewScreen">
    /// 미리보기를 만들 때마다 부르는 현재 주 화면 (픽셀 크기, 배율). 모르면 0 → Core가 1920×1080, 배율 1로 계산한다.
    /// </param>
    /// <param name="systemFonts">글꼴 목록. 없으면 화면 시스템에서 읽는다 (테스트에서는 직접 넘긴다).</param>
    /// <param name="startupRegistrationAllowed">
    /// 자동 실행 등록을 바꿔도 되는지. 없으면 설치 프로그램으로 설치됐는지(<see cref="UpdateService.IsSupported"/>)를 따른다.
    /// 공존 기간에는 개발용 새 앱이 설치된 앱의 등록(같은 Run 값)을 빼앗지 않게 설치된 경우에만 허용한다.
    /// 교체(세션 4) 뒤에는 이 제한을 다시 볼 수 있다.
    /// </param>
    public ManagerViewModel(PresetService presets, InfoWidgetController widget, PresetApplier applier, ISettingsStore settings,
        UpdateService updates, ImageWidgetViewModel image, IThemeService theme, FileWidgetSettingsViewModel files,
        MediaWidgetSettingsViewModel media, IStartupRegistration startup, IDialogService dialogs,
        IPlatformCapabilities capabilities, Action<UiTheme> applyTheme, ImageLoader imageLoader, Func<PreviewScreen> previewScreen,
        IEnumerable<string>? systemFonts = null, bool? startupRegistrationAllowed = null)
    {
        _imageLoader = imageLoader;
        _previewScreen = previewScreen;
        Image = image;
        Files = files;
        Media = media;
        StartupOptionEnabled = startupRegistrationAllowed ?? updates.IsSupported;
        Media.IsSupported = capabilities.SupportsMediaSessions;
        _updates = updates;
        _updateStatus = IdleUpdateStatus();
        _presets = presets;
        _widget = widget;
        _applier = applier;
        _settings = settings;
        _startup = startup;
        _dialogs = dialogs;
        _capabilities = capabilities;
        _applyTheme = applyTheme;
        _startWithWindows = startup.IsEnabled;
        _isDarkMode = settings.Current.UiTheme == UiTheme.Dark;
        FontChoices = [BuiltInFont, .. (systemFonts ?? ReadSystemFonts()).Distinct().Order().Select(f => new FontChoice(f))];
        _languages = BuildLanguages();
        var saved = Localizer.Parse(settings.Current.Language);
        _selectedLanguage = _languages.First(l => l.Value == saved);
        GraphColor = new ColorPickerViewModel("Color.Name.Graph", theme.GetAccentColor, _ => PushWidget());
        ReloadPresets();
        LoadWidget();
        _widget.LayoutChanged += OnWidgetLayoutChanged;
        Localizer.Instance.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>창이 닫힐 때 호출 (이벤트 구독 해제).</summary>
    public void Detach()
    {
        _widget.LayoutChanged -= OnWidgetLayoutChanged;
        Localizer.Instance.LanguageChanged -= OnLanguageChanged;
        Image.Detach();
        Files.Detach();
        Media.Detach();
    }

    /// <summary>트레이 메뉴 등 다른 곳에서 바뀐 표시 상태를 체크박스에 반영.</summary>
    private void OnWidgetLayoutChanged(object? sender, EventArgs e)
    {
        if (_loadingWidget)
            return;
        _loadingWidget = true;
        WidgetVisible = _widget.Layout.Visible;
        EditMode = _widget.IsEditMode;
        _loadingWidget = false;
    }

    /// <summary>"Image widget" 탭.</summary>
    public ImageWidgetViewModel Image { get; }

    /// <summary>"File widget" 탭.</summary>
    public FileWidgetSettingsViewModel Files { get; }

    /// <summary>"Media widget" 탭.</summary>
    public MediaWidgetSettingsViewModel Media { get; }

    // ================= 언어 =================
    /// <summary>System, English, 한국어. 언어가 바뀌면 새 목록으로 바뀐다 (System의 이름이 지금 언어를 따라서).</summary>
    [ObservableProperty] private IReadOnlyList<LanguageOption> _languages;

    /// <summary>고른 언어. 바꾸면 바로 적용하고 저장한다.</summary>
    [ObservableProperty] private LanguageOption _selectedLanguage;

    private static IReadOnlyList<LanguageOption> BuildLanguages()
    {
        var loc = Localizer.Instance;
        return
        [
            new(AppLanguage.System, loc["Language.System"]),
            new(AppLanguage.English, loc["Language.English"]),
            new(AppLanguage.Korean, loc["Language.Korean"]),
        ];
    }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        // 콤보 상자는 목록(ItemsSource)이 바뀌는 동안 null을 넣을 수 있다. 다음 언어 변경 때 다시 채워진다.
        if (_syncingLanguage || value is null)
            return;
        Localizer.Instance.Apply(value.Value);
        _settings.Current.Language = value.Value.ToString();
        _settings.Save();
    }

    /// <summary>
    /// 언어가 바뀌었을 때: 값이 굳어 있는 문구를 다시 만든다. 입력 중인 이름·선택·이미 표시된 Status는 그대로 둔다
    /// (Status는 다음 동작 때 새 언어로 바뀐다).
    /// </summary>
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        // 지금 적용된 언어로 선택을 다시 맞춘다 (선택이 잠깐 null이었어도 된다)
        _syncingLanguage = true;
        var current = Localizer.Instance.Language;
        Languages = BuildLanguages();
        SelectedLanguage = Languages.First(l => l.Value == current);
        _syncingLanguage = false;

        foreach (var item in Presets)
            item.RefreshLanguage();
        foreach (var section in Sections)
            section.RefreshLanguage();
        BuiltInFont.RefreshLanguage();
        GraphColor.RefreshLanguage();
        if (_updateStatusIdle)
            UpdateStatus = IdleUpdateStatus();
        RebuildPreview(keepCurrentUntilLoaded: true); // 요약 줄은 만들 때의 언어로 굳어 있다
    }

    // ================= 이 OS에서 보여 줄 항목 =================
    public bool ShowWallpaperOption => _capabilities.SupportsWallpaper;
    public bool ShowThemeOption => _capabilities.SupportsThemeColors;
    public bool ShowIconsOption => _capabilities.SupportsDesktopIcons;
    public bool ShowStartupOption => _capabilities.SupportsStartupRegistration;
    public bool ShowMediaOption => _capabilities.SupportsMediaSessions;

    // ================= 프리셋 =================
    public ObservableCollection<PresetItemViewModel> Presets { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(OverwriteCommand), nameof(RenameCommand), nameof(DeleteCommand))]
    private PresetItemViewModel? _selectedPreset;

    /// <summary>고른 프리셋의 미리보기 (선택이 없으면 null). 선택·언어가 바뀌면 새로 만든다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private PresetPreviewViewModel? _preview;

    /// <summary>미리보기가 있는지. false면 "현재 바탕화면 저장" 폼을 보여준다.</summary>
    public bool HasPreview => Preview is not null;

    /// <summary>목록을 다시 읽는 중 (목록이 비면서 화면이 선택을 지워도 미리보기를 지우지 않는다).</summary>
    private bool _reloadingPresets;

    /// <summary>그림을 다 읽으면 지금 미리보기와 바꿔 끼울 미리보기. 그 사이 선택이 바뀌면 버린다.</summary>
    private PresetPreviewViewModel? _pendingPreview;

    /// <summary>마지막으로 시작한 미리보기 준비가 끝나는 작업 (테스트가 기다린다).</summary>
    internal Task PreviewReady { get; private set; } = Task.CompletedTask;

    partial void OnSelectedPresetChanged(PresetItemViewModel? value)
    {
        if (!_reloadingPresets)
            RebuildPreview();
    }

    /// <summary>
    /// 지금 선택으로 미리보기를 새로 만들고 그림 읽기를 시작한다 (기다리지 않는다).
    /// 앞 미리보기의 읽기가 늦게 끝나도 그 결과는 앞 미리보기에만 들어가서 지금 미리보기에 닿지 않는다.
    /// <paramref name="keepCurrentUntilLoaded"/>면 같은 화면을 다시 그리는 경우라(목록 다시 읽기, 언어 변경)
    /// 지금 미리보기를 그대로 두고, 새 미리보기의 그림을 다 읽은 뒤 바꿔 끼운다 (빈 그림으로 깜박이지 않게).
    /// </summary>
    private void RebuildPreview(bool keepCurrentUntilLoaded = false)
    {
        _pendingPreview = null;
        if (SelectedPreset?.Preset is not { } preset)
        {
            Preview = null;
            PreviewReady = Task.CompletedTask;
            return;
        }
        var layout = PresetPreviewLayout.Create(preset, _presets.GetDirectory(preset), _previewScreen(), _capabilities);
        var next = new PresetPreviewViewModel(layout, _imageLoader);
        var loading = next.LoadImagesAsync();
        if (!keepCurrentUntilLoaded || Preview is null || loading.IsCompleted)
        {
            Preview = next;
            PreviewReady = loading;
            return;
        }
        _pendingPreview = next;
        PreviewReady = SwapWhenLoadedAsync(next, loading);
    }

    private async Task SwapWhenLoadedAsync(PresetPreviewViewModel next, Task loading)
    {
        try
        {
            await loading;
        }
        catch (Exception)
        {
            // 읽기 실패는 미리보기가 "사진 없음"으로 보여 준다. 바꿔 끼우기는 그대로 한다
        }
        if (ReferenceEquals(_pendingPreview, next))
        {
            _pendingPreview = null;
            Preview = next;
        }
    }

    /// <summary>선택을 풀어서 저장 폼으로 돌아감.</summary>
    [RelayCommand]
    private void NewPreset() => SelectedPreset = null;

    [ObservableProperty] private string _newPresetName = "";
    [ObservableProperty] private bool _includeWallpaper = true;
    [ObservableProperty] private bool _includeTheme = true;
    [ObservableProperty] private bool _includeIcons = true;
    [ObservableProperty] private bool _includeWidget = true;
    [ObservableProperty] private bool _includeImageWidget = true;
    [ObservableProperty] private bool _includeFileWidget = true;
    [ObservableProperty] private bool _includeMediaWidget = true;
    [ObservableProperty] private string _status = "";

    /// <summary>이 OS에서 되는 항목 (안 되는 항목은 저장하지도, 덮어쓰지도 않는다).</summary>
    private PresetParts SupportedParts => PresetPartsSupport.For(_capabilities);

    /// <summary>체크된 항목 중 이 OS에서 되는 것만. 안 되는 항목은 체크가 켜져 있어도 저장하지 않는다.</summary>
    private PresetParts SelectedParts =>
        ((IncludeWallpaper ? PresetParts.Wallpaper : 0) | (IncludeTheme ? PresetParts.Theme : 0)
        | (IncludeIcons ? PresetParts.Icons : 0) | (IncludeWidget ? PresetParts.Widget : 0)
        | (IncludeImageWidget ? PresetParts.ImageWidget : 0) | (IncludeFileWidget ? PresetParts.FileWidget : 0)
        | (IncludeMediaWidget ? PresetParts.MediaWidget : 0)) & SupportedParts;

    private void ReloadPresets(string? selectId = null)
    {
        selectId ??= SelectedPreset?.Preset.Id;
        _reloadingPresets = true;
        try
        {
            Presets.Clear();
            foreach (var p in _presets.GetAll())
                Presets.Add(new PresetItemViewModel(p, p.Id == _settings.Current.LastAppliedPresetId));
            SelectedPreset = Presets.FirstOrDefault(p => p.Preset.Id == selectId);
        }
        finally
        {
            _reloadingPresets = false;
        }
        RebuildPreview(keepCurrentUntilLoaded: true);
    }

    [RelayCommand]
    private void SaveNew()
    {
        var loc = Localizer.Instance;
        var parts = SelectedParts;
        if (parts == PresetParts.None)
        {
            Status = loc["Preset.Status.SelectAtLeastOne"];
            return;
        }
        var name = string.IsNullOrWhiteSpace(NewPresetName)
            ? loc.Format("Preset.DefaultName", DateTime.Now.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture))
            : NewPresetName.Trim();
        var preset = Run(() => _presets.Capture(name, parts));
        if (preset is null)
            return;
        NewPresetName = "";
        ReloadPresets(preset.Id);
        Status = loc.Format("Preset.Status.Saved", name);
    }

    private bool HasSelection() => SelectedPreset is not null;

    /// <summary>적용하는 동안 버튼은 비활성화되지만 창은 계속 반응한다.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ApplyAsync()
    {
        var loc = Localizer.Instance;
        var preset = SelectedPreset!.Preset;
        Status = loc.Format("Preset.Status.Applying", preset.Name);
        try
        {
            if (!await _applier.ApplyAsync(preset))
            {
                Status = loc["Preset.Status.Busy"];
                return;
            }
        }
        catch (Exception ex)
        {
            Status = loc.Format("Preset.Status.Error", ex.Message);
            return;
        }
        LoadWidget();
        ReloadPresets();
        Status = loc.Format("Preset.Status.Applied", preset.Name);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task OverwriteAsync()
    {
        var preset = SelectedPreset!.Preset;
        if (!await _dialogs.ConfirmAsync(Localizer.Instance.Format("Preset.Overwrite.Confirm", preset.Name)))
            return;
        // 프리셋에 원래 들어 있던 항목만 덮어쓴다 (예전 프리셋은 그 뒤에 생긴 위젯도 더해서)
        // 이 OS에서 안 되는 항목은 빼서, 다른 OS에서 만든 프리셋의 그 항목이 빈 값으로 바뀌지 않게 한다
        var saved = Run(() => _presets.Overwrite(preset, preset.OverwriteParts & SupportedParts));
        ReloadPresets();
        // 저장이 실패했으면 Run이 남긴 오류 문구를 성공 문구로 덮지 않는다
        if (saved is not null)
            Status = Localizer.Instance.Format("Preset.Status.Overwrote", preset.Name);
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RenameAsync()
    {
        var loc = Localizer.Instance;
        var preset = SelectedPreset!.Preset;
        var newName = await _dialogs.AskTextAsync(loc["Preset.Rename.Title"], loc["Preset.Rename.Label"], preset.Name);
        if (string.IsNullOrWhiteSpace(newName))
            return;
        Run(() => _presets.Rename(preset, newName.Trim()));
        ReloadPresets();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var preset = SelectedPreset!.Preset;
        if (!await _dialogs.ConfirmAsync(Localizer.Instance.Format("Preset.Delete.Confirm", preset.Name), warning: true))
            return;
        Run(() => _presets.Delete(preset));
        ReloadPresets();
    }

    [RelayCommand]
    private void OpenDataFolder() => Run(() =>
    {
#if WINDOWS
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDirectory}\"") { UseShellExecute = true });
#else
        Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { AppPaths.DataDirectory } });
#endif
    });

    // ================= 위젯 =================
    public IReadOnlyList<WidgetStyleOption> Styles { get; } = WidgetStyleOption.All;

    /// <summary>내장 글꼴 칸 (목록 맨 앞, 저장 값 null).</summary>
    private FontChoice BuiltInFont { get; } = new(null);

    /// <summary>내장 글꼴 + 설치된 시스템 글꼴. 저장된 글꼴이 시스템에 없으면 뒤에 더한다 (선택이 사라지지 않게).</summary>
    public ObservableCollection<FontChoice> FontChoices { get; }

    private static List<string> ReadSystemFonts()
    {
        try
        {
            return FontManager.Current.SystemFonts.Select(f => f.Name).ToList();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException)
        {
            return []; // 화면 시스템이 아직 없으면 내장 글꼴만
        }
    }

    /// <summary>고른 글꼴. 콤보 상자가 잠깐 null을 넣으면 저장된 글꼴을 그대로 둔다.</summary>
    [ObservableProperty] private FontChoice? _font;

    public ObservableCollection<SectionToggleViewModel> Sections { get; } = [];

    [ObservableProperty] private SectionToggleViewModel? _selectedSection;
    [ObservableProperty] private bool _widgetVisible;
    [ObservableProperty] private bool _editMode;
    [ObservableProperty] private WidgetStyle _style;
    [ObservableProperty] private double _widgetOpacity;
    [ObservableProperty] private double _widgetWidth;
    [ObservableProperty] private double _widgetHeight;
    [ObservableProperty] private double _widgetScale;

    /// <summary>그래프 색 (색 표 + 시스템 강조색).</summary>
    public ColorPickerViewModel GraphColor { get; }

    private void LoadWidget()
    {
        _loadingWidget = true;
        var l = _widget.Layout;
        WidgetVisible = l.Visible;
        EditMode = _widget.IsEditMode;
        Style = l.Style;
        WidgetOpacity = l.Opacity;
        WidgetWidth = l.Width;
        WidgetHeight = l.Height;
        WidgetScale = l.Scale;
        GraphColor.Load(l.AccentColor);
        Font = FindFont(l.FontFamily);

        Sections.Clear();
        foreach (var kind in l.Sections)
            Sections.Add(CreateToggle(kind, true));
        foreach (var kind in Enum.GetValues<WidgetSection>().Except(l.Sections))
            Sections.Add(CreateToggle(kind, false));
        _loadingWidget = false;
    }

    private FontChoice FindFont(string? family)
    {
        if (string.IsNullOrWhiteSpace(family))
            return BuiltInFont;
        family = family.Trim();
        var found = FontChoices.FirstOrDefault(f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase));
        if (found is null)
        {
            found = new FontChoice(family);
            FontChoices.Add(found);
        }
        return found;
    }

    private SectionToggleViewModel CreateToggle(WidgetSection kind, bool enabled)
    {
        var vm = new SectionToggleViewModel(kind, enabled);
        // 이름만 다시 읽는 알림에는 위젯을 다시 저장하지 않는다
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SectionToggleViewModel.IsEnabled))
                PushWidget();
        };
        return vm;
    }

    partial void OnWidgetVisibleChanged(bool value) => PushWidget();
    partial void OnStyleChanged(WidgetStyle value) => PushWidget();
    partial void OnWidgetOpacityChanged(double value) => PushWidget();
    partial void OnWidgetWidthChanged(double value) => PushWidget();
    partial void OnWidgetHeightChanged(double value) => PushWidget();
    partial void OnWidgetScaleChanged(double value) => PushWidget();
    partial void OnFontChanged(FontChoice? value)
    {
        if (value is not null)
            PushWidget();
    }

    partial void OnEditModeChanged(bool value)
    {
        if (!_loadingWidget)
            _widget.SetEditMode(value);
    }

    [RelayCommand]
    private void MoveSectionUp() => MoveSection(-1);

    [RelayCommand]
    private void MoveSectionDown() => MoveSection(+1);

    private void MoveSection(int delta)
    {
        if (SelectedSection is null)
            return;
        var i = Sections.IndexOf(SelectedSection);
        var j = i + delta;
        if (j < 0 || j >= Sections.Count)
            return;
        Sections.Move(i, j);
        PushWidget();
    }

    /// <summary>설정 창에서 바꾼 값을 즉시 위젯에 반영 (위치는 유지).</summary>
    private void PushWidget()
    {
        if (_loadingWidget)
            return;
        _widget.Update(l =>
        {
            l.Visible = WidgetVisible;
            l.Style = Style;
            l.Opacity = WidgetOpacity;
            l.Width = WidgetWidth;
            l.Height = WidgetHeight;
            l.Scale = WidgetScale;
            l.AccentColor = GraphColor.Color;
            if (Font is not null)
                l.FontFamily = Font.Family;
            l.Sections = Sections.Where(s => s.IsEnabled).Select(s => s.Kind).ToList();
        });
    }

    // ================= 테마 =================
    [ObservableProperty] private bool _isDarkMode;

    partial void OnIsDarkModeChanged(bool value)
    {
        var theme = value ? UiTheme.Dark : UiTheme.Light;
        _applyTheme(theme);
        _settings.Current.UiTheme = theme;
        _settings.Save();
    }

    // ================= 일반 =================
    [ObservableProperty] private bool _startWithWindows;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "XAML 바인딩은 인스턴스 속성이 필요하다")]
    public string DataDirectory => AppPaths.DataDirectory;

    public string Version => _updates.CurrentVersion;

    // ================= 업데이트 =================
    public bool UpdatesSupported => _updates.IsSupported;

    [ObservableProperty] private string _updateStatus;

    private string IdleUpdateStatus() =>
        Localizer.Instance[_updates.IsSupported ? "Update.Idle.Supported" : "Update.Idle.Unsupported"];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckUpdatesCommand), nameof(InstallUpdateCommand))]
    private bool _isUpdating;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool _updateAvailable;

    private bool CanCheckUpdates() => UpdatesSupported && !IsUpdating;

    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    private async Task CheckUpdatesAsync()
    {
        var loc = Localizer.Instance;
        IsUpdating = true;
        _updateStatusIdle = false;
        UpdateStatus = loc["Update.Checking"];
        try
        {
            _pendingUpdate = await _updates.CheckAsync();
            UpdateAvailable = _pendingUpdate is not null;
            UpdateStatus = _pendingUpdate is null
                ? loc.Format("Update.Latest", Version)
                : loc.Format("Update.Available", _pendingUpdate.TargetFullRelease.Version);
        }
        catch (Exception ex)
        {
            UpdateStatus = loc.Format("Update.CheckFailed", ex.Message);
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private bool CanInstallUpdate() => UpdateAvailable && !IsUpdating;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (_pendingUpdate is null)
            return;
        var loc = Localizer.Instance;
        IsUpdating = true;
        _updateStatusIdle = false;
        try
        {
            await _updates.DownloadAsync(_pendingUpdate,
                p => Dispatcher.UIThread.Post(() => UpdateStatus = loc.Format("Update.Downloading", p)));
            UpdateStatus = loc["Update.Restarting"];
            _settings.Save();
            _updates.ApplyAndRestart(_pendingUpdate); // 앱이 바로 종료된다
        }
        catch (Exception ex)
        {
            UpdateStatus = loc.Format("Update.Failed", ex.Message);
            IsUpdating = false;
        }
    }

    /// <summary>자동 실행 체크박스를 쓸 수 있는지. 설치되지 않은 개발 실행에서는 설치된 앱의 등록을 건드리지 않게 막는다.</summary>
    public bool StartupOptionEnabled { get; }

    /// <summary>체크박스가 막힌 이유를 아래에 안내할지.</summary>
    public bool ShowStartupUnavailableHint => ShowStartupOption && !StartupOptionEnabled;

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (ShowStartupOption && StartupOptionEnabled)
            Run(() => _startup.Set(value, Environment.ProcessPath!));
    }

    private T? Run<T>(Func<T> action) where T : class
    {
        try
        {
            return action();
        }
        catch (Exception ex)
        {
            Status = Localizer.Instance.Format("Preset.Status.Error", ex.Message);
            return null;
        }
    }

    private void Run(Action action) => Run<object>(() =>
    {
        action();
        return new object();
    });
}
