namespace MoniMS.Avalonia.Services;

/// <summary>
/// 앱 종료 요청을 한곳으로 모은다. 트레이 Exit, 다른 실행의 종료 요청, 리눅스의 설정 창 닫기가 모두 이것을 부른다.
/// 여러 번 불려도 <see cref="Requested"/>는 처음 한 번만 일어난다 (Shutdown이 다시 불리지 않도록).
/// UI 스레드에서 부른다.
/// </summary>
public sealed class AppExit
{
    /// <summary>처음 종료를 요청했을 때.</summary>
    public event EventHandler? Requested;

    public bool IsRequested { get; private set; }

    public void Request()
    {
        if (IsRequested)
            return;
        IsRequested = true;
        Requested?.Invoke(this, EventArgs.Empty);
    }
}
