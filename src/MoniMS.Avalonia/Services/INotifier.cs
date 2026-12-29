namespace MoniMS.Avalonia.Services;

/// <summary>사용자에게 알림(트레이 풍선 등)을 띄운다. 실패해도 호출한 쪽 작업은 계속되어야 한다.</summary>
public interface INotifier
{
    void Notify(string title, string message, bool warning = false);
}
