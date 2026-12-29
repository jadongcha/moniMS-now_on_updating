using Microsoft.Extensions.Logging;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Services;

/// <summary>처리되지 않은 화면 오류를 로그에 남기고 오류 창으로 알린다 (WPF 앱과 같은 문구). 창은 한 번에 하나만 띄운다.</summary>
public sealed class UiErrorReporter(IDialogService dialogs, ILogger<UiErrorReporter> logger)
{
    private bool _showing;

    public void Report(Exception ex)
    {
        logger.LogError(ex, "UI exception");
        // 같은 오류가 되풀이되어도 창이 쌓이지 않게, 열려 있으면 로그만 남긴다
        if (_showing)
            return;
        _showing = true;
        _ = ShowAsync(ex);
    }

    private async Task ShowAsync(Exception ex)
    {
        try
        {
            await dialogs.ShowErrorAsync(Localizer.Instance.Format("Error.Unexpected", ex.Message));
        }
        catch (Exception dialogEx)
        {
            logger.LogWarning(dialogEx, "Could not show the error dialog");
        }
        finally
        {
            _showing = false;
        }
    }
}
