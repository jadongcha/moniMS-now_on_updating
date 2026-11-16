namespace MoniMS.Core.Tray;

/// <summary>
/// 알림 영역(트레이) 아이콘. Windows는 Win32로, 리눅스는 앱이 Avalonia로 만든다.
/// Dispose하면 아이콘을 지운다.
/// </summary>
public interface ITrayIcon : IDisposable
{
    /// <summary>메뉴를 열 때마다 부른다 (항상 지금 상태와 언어로 보이도록). null이면 메뉴를 띄우지 않는다.</summary>
    Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }

    /// <summary>아이콘을 두 번 눌렀을 때.</summary>
    event EventHandler? DoubleClicked;

    /// <summary>아이콘을 보인다.</summary>
    void Show();

    /// <summary>알림 풍선을 띄운다. warning이면 경고 아이콘.</summary>
    void Notify(string title, string message, bool warning);
}
