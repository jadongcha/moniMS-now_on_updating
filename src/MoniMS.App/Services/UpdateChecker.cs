using Microsoft.Extensions.Logging;
using MoniMS.Core.Localization;

namespace MoniMS.App.Services;

/// <summary>
/// 시작하고 잠시 뒤 업데이트를 확인해서, 있으면 알림만 띄운다 (WPF의 CheckForUpdatesInBackgroundAsync).
/// <paramref name="check"/>는 새 버전 문자열, 없거나 지원하지 않으면 null을 돌려준다.
/// </summary>
public sealed class UpdateChecker(
    Func<CancellationToken, Task<string?>> check,
    INotifier notifier,
    ILogger<UpdateChecker> logger,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>시도 간격. Windows 시작 직후에는 아직 인터넷이 안 될 때가 많아서 실패하면 다시 시도한다.</summary>
    public static IReadOnlyList<TimeSpan> Delays { get; } =
        [TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30)];

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public async Task RunAsync(CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < Delays.Count; attempt++)
        {
            string? version;
            try
            {
                await _delay(Delays[attempt], cancellation);
                version = await check(cancellation);
                // 확인을 기다리는 동안 앱이 끝나기 시작했으면 알림을 띄우지 않는다 (아래 조용한 취소로 간다)
                cancellation.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                return; // 앱이 끝나는 중
            }
            catch (Exception ex)
            {
                if (attempt == Delays.Count - 1)
                    logger.LogWarning(ex, "Background update check failed");
                else
                    logger.LogInformation("Background update check failed, retrying later: {Message}", ex.Message);
                continue;
            }

            // 확인은 끝났다. 알림을 못 띄워도 다시 확인하지 않는다 (다시 확인하면 알림이 두 번 갈 수 있다)
            if (version is not null)
            {
                try
                {
                    notifier.Notify(Localizer.Instance["Notify.Update.Title"],
                        Localizer.Instance.Format("Notify.Update", version));
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Showing the update notification failed");
                }
            }
            return;
        }
    }
}
