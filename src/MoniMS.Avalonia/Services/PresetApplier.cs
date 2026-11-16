using Microsoft.Extensions.Logging;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 프리셋을 적용하고 마지막으로 적용한 프리셋을 기억한다 (WPF의 TrayIconService.ApplyPresetAsync).
/// 결과는 로그와 알림으로 알린다.
/// </summary>
public sealed class PresetApplier(PresetService presets, ISettingsStore settings, INotifier notifier, ILogger<PresetApplier> logger)
{
    private bool _applying;

    /// <summary>프리셋을 적용하는 중인가 (트레이 메뉴 등에서 항목을 잠글 때 쓴다).</summary>
    public bool IsApplying => _applying;

    /// <summary>
    /// 적용하는 동안 UI는 멈추지 않는다. 다른 프리셋을 적용하는 중이면 false (연달아 눌러서 두 프리셋이 섞이지 않도록).
    /// </summary>
    public async Task<bool> ApplyAsync(Preset preset)
    {
        if (_applying)
            return false;
        _applying = true;
        try
        {
            var result = await presets.ApplyAsync(preset);
            settings.Current.LastAppliedPresetId = preset.Id;
            settings.Save();
            if (result.Warnings.Count > 0)
            {
                logger.LogWarning("Applied preset {Name} with issues: {Warnings}", preset.Name, string.Join("; ", result.Warnings));
                notifier.Notify(Localizer.Instance.Format("Notify.PresetIssues.Title", preset.Name),
                    string.Join("\n",result.Warnings), warning: true);
            }
            else
            {
                logger.LogInformation("Applied preset {Name}", preset.Name);
                notifier.Notify(Localizer.Instance["Notify.PresetApplied.Title"],
                    Localizer.Instance.Format("Notify.PresetApplied", preset.Name));
            }
            return true;
        }
        finally
        {
            _applying = false;
        }
    }
}
