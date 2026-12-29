using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 알림을 트레이 아이콘으로 보낸다 (Windows는 풍선, 리눅스는 아이콘이 로그만 남긴다).
/// 내용은 언제나 로그에도 남긴다. 아이콘은 UI 스레드에서만 다루므로 다른 스레드에서 부르면 UI 스레드로 넘긴다.
/// </summary>
public sealed class TrayNotifier(ITrayIcon icon, ILogger<TrayNotifier> logger) : INotifier
{
    public void Notify(string title, string message, bool warning = false)
    {
        if (warning)
            logger.LogWarning("Notification: {Title}: {Message}", title, message);
        else
            logger.LogInformation("Notification: {Title}: {Message}", title, message);

        if (Dispatcher.UIThread.CheckAccess())
            Send(title, message, warning);
        else
            Dispatcher.UIThread.Post(() => Send(title, message, warning));
    }

    private void Send(string title, string message, bool warning)
    {
        // 알림이 실패해도 알린 쪽의 작업(프리셋 적용 등)은 계속되어야 한다
        try
        {
            icon.Notify(title, message, warning);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Showing the notification failed: {Title}", title);
        }
    }
}
