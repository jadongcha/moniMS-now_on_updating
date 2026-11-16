using Microsoft.Extensions.Logging;
using MoniMS.Core;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;
using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 트레이 메뉴의 내용과 각 항목의 동작 (WPF의 TrayIconService.BuildMenu와 같은 규칙).
/// 메뉴는 열릴 때마다 Build()로 최신 상태에서 다시 만든다.
/// </summary>
public sealed class TrayMenuBuilder(PresetService presets, PresetApplier applier, ISettingsStore settings, TrayWidgets widgets,
    IPlatformCapabilities capabilities, INotifier notifier, Action showSettings, Action exit, ILogger<TrayMenuBuilder> logger)
{
    /// <summary>프리셋 이름에 붙이는 시각 (시험에서 바꾼다).</summary>
    internal Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public IReadOnlyList<TrayMenuItem> Build()
    {
        var loc = Localizer.Instance;
        var applying = applier.IsApplying;
        var items = new List<TrayMenuItem>
        {
            // 앱 이름이라 번역하지 않는다
            new("MoniMS", IsEnabled: false, IsBold: true),
            TrayMenuItem.Separator,
            new(loc[applying ? "Tray.Applying" : "Tray.ApplyPreset"], IsEnabled: !applying, Children: BuildPresetList()),
            new(loc["Tray.SavePreset"], () => Run(SaveCurrent)),
            TrayMenuItem.Separator,
            Toggle(loc["Tray.ShowWidget"], widgets.Info, requireAvailable: false),
            Toggle(loc["Tray.ShowImage"], widgets.Image, requireAvailable: true),
            Toggle(loc["Tray.ShowFiles"], widgets.Files, requireAvailable: true),
        };
        if (capabilities.SupportsMediaSessions)
            items.Add(Toggle(loc["Tray.ShowMedia"], widgets.Media, requireAvailable: false));
        items.Add(EditItem(loc["Tray.EditWidgets"]));
        items.Add(TrayMenuItem.Separator);
        items.Add(new(loc["Tray.Settings"], () => Run(showSettings)));
        items.Add(new(loc["Tray.Exit"], () => Run(exit)));
        return items;
    }

    private List<TrayMenuItem> BuildPresetList()
    {
        var all = presets.GetAll();
        if (all.Count == 0)
            return [new(Localizer.Instance["Tray.NoPresets"], IsEnabled: false)];
        var lastId = settings.Current.LastAppliedPresetId;
        // 클릭 동작은 async void가 되지 않게 시작만 하고, 예외는 ApplyFromTrayAsync가 알린다
        return [.. all.Select(p => new TrayMenuItem(p.Name, () => _ = ApplyFromTrayAsync(p), IsChecked: p.Id == lastId))];
    }

    /// <summary>메뉴에서 프리셋을 적용한다. 실패해도 예외는 밖으로 나오지 않고 로그와 알림으로 알린다.</summary>
    internal async Task ApplyFromTrayAsync(Preset preset)
    {
        try
        {
            await applier.ApplyAsync(preset);
        }
        catch (Exception ex)
        {
            ReportFailure(ex, "Applying preset from the tray failed");
        }
    }

    private void SaveCurrent()
    {
        var name = Localizer.Instance.Format("Tray.PresetName", Now().ToString("MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        presets.Capture(name, PresetPartsSupport.For(capabilities));
        notifier.Notify(Localizer.Instance["Notify.PresetSaved.Title"], Localizer.Instance.Format("Notify.PresetSaved", name));
    }

    /// <summary>켜기·끄기 항목. 누르면 메뉴를 만들 때의 체크 상태를 뒤집는다.</summary>
    private TrayMenuItem Toggle(string text, TrayWidget widget, bool requireAvailable)
    {
        var available = !requireAvailable || widget.IsAvailable();
        var isChecked = available && widget.IsVisible();
        return new TrayMenuItem(text, () => Run(() => widget.SetVisible(!isChecked)), IsChecked: isChecked, IsEnabled: available);
    }

    /// <summary>
    /// 위젯을 모두 함께 편집 (사진·파일·음악 위젯은 크기 조절도). 켤 때 숨겨진 위젯은 보이게 한다.
    /// 사진·파일은 쓸 수 있을 때만, 음악은 켜 둔 경우에만 (끌 때는 항상).
    /// </summary>
    private TrayMenuItem EditItem(string text)
    {
        var mediaSupported = capabilities.SupportsMediaSessions;
        var isChecked = widgets.Info.IsEditMode() || widgets.Image.IsEditMode() || widgets.Files.IsEditMode()
            || (mediaSupported && widgets.Media.IsEditMode());
        return new TrayMenuItem(text, () => Run(() =>
        {
            var on = !isChecked;
            SetEdit(widgets.Info, on, true);
            SetEdit(widgets.Image, on, widgets.Image.IsAvailable());
            SetEdit(widgets.Files, on, widgets.Files.IsAvailable());
            if (mediaSupported && (!on || widgets.Media.IsVisible()))
                widgets.Media.SetEditMode(on);
        }), IsChecked: isChecked);
    }

    private static void SetEdit(TrayWidget widget, bool on, bool available)
    {
        if (!available)
            return;
        if (on && !widget.IsVisible())
            widget.SetVisible(true);
        widget.SetEditMode(on);
    }

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ReportFailure(ex, "Tray menu action failed");
        }
    }

    private void ReportFailure(Exception ex, string logMessage)
    {
        logger.LogError(ex, "{Message}", logMessage);
        notifier.Notify(Localizer.Instance["Notify.Error.Title"], ex.Message, warning: true);
    }
}
