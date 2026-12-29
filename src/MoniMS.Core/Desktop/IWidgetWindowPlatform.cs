namespace MoniMS.Core.Desktop;

/// <param name="Activatable">클릭하면 활성화되어 키보드 입력을 받는 창 (파일 위젯 등).</param>
/// <param name="SnapInset">창 가장자리에서 보이는 카드까지의 투명한 여백 (DIP). 자석은 카드끼리 맞춘다.</param>
public sealed record WidgetWindowOptions(bool Activatable, double SnapInset = 0);

/// <summary>
/// 위젯 창을 바탕화면에 붙이는 OS별 기능. 창은 네이티브 핸들로만 다루므로 UI 프레임워크에 묶이지 않는다.
/// </summary>
public interface IWidgetWindowPlatform
{
    /// <summary>창을 바탕화면에 붙인다. 숨겼다 다시 보이면 OS가 설정을 지우므로 Show할 때마다 부른다.</summary>
    void Apply(nint handle, WidgetWindowOptions options);

    /// <summary>클릭 통과를 켜고 끈다. 상태는 기억되어 Apply를 다시 불러도 유지된다.</summary>
    void SetClickThrough(nint handle, bool enabled);

    /// <summary>창 메시지를 가로채 바탕화면 고정을 유지한다.</summary>
    /// <returns>null이면 기본 처리를 계속한다.</returns>
    nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam);

    /// <summary>다른 창이 위젯을 통째로 가렸는지.</summary>
    bool IsOccluded(nint handle);

    /// <summary>창이 닫힐 때 그 창의 기억된 상태를 지운다.</summary>
    void Forget(nint handle);

    /// <summary>바탕화면 셸이 다시 시작되었을 때 (Windows의 explorer.exe 재시작).</summary>
    event EventHandler? DesktopRestarted;

    /// <summary>화면이 잠기거나(true) 풀릴 때(false). 아무 스레드에서나 온다.</summary>
    event EventHandler<bool>? SessionLockChanged;
}
