namespace MoniMS.Platform.Linux.Desktop;

/// <summary>루트 좌표의 창 사각형 (픽셀).</summary>
internal readonly record struct X11Rect(int X, int Y, int Width, int Height);

/// <summary>
/// 위젯 창에 쓰는 X11 호출만 모은 좁은 약속. 실제 구현은 <see cref="X11Display"/>이고, 테스트는 가짜로 바꿔
/// 어떤 원자와 값을 보냈는지 확인한다. UI 스레드에서만 부른다.
/// </summary>
internal interface IX11Display : IDisposable
{
    nint InternAtom(string name);

    /// <summary>창의 원자 목록 속성(XA_ATOM, 32비트)에 덧붙인다 (PropModeAppend).</summary>
    void AppendAtoms(nint window, nint property, IReadOnlyList<nint> atoms);

    /// <summary>루트 창에 _NET_WM_STATE 클라이언트 메시지를 보낸다 (창 관리자가 이미 관리 중인 창의 상태 바꾸기).</summary>
    void SendNetWmState(nint window, bool add, nint first, nint second);

    /// <summary>입력 영역을 비워 클릭이 창을 통과하게 한다 (XShape ShapeInput).</summary>
    void SetInputShapeEmpty(nint window);

    /// <summary>입력 영역을 창 전체로 되돌린다.</summary>
    void ResetInputShape(nint window);

    /// <summary>루트 창의 창 목록 속성 (예: _NET_CLIENT_LIST_STACKING, 아래에서 위 순서).</summary>
    IReadOnlyList<nint> GetRootWindowList(nint property);

    /// <summary>창의 원자 목록 속성 (예: _NET_WM_STATE).</summary>
    IReadOnlyList<nint> GetAtoms(nint window, nint property);

    /// <summary>창이 맵되어 보이면 루트 좌표 사각형, 아니면 null.</summary>
    X11Rect? GetFrameRect(nint window);

    void Flush();
}
