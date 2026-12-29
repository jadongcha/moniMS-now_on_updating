namespace MoniMS.Core.Media;

/// <summary>OS의 미디어 제어로 재생 중인 앱을 지켜보고 조작한다.</summary>
/// <remarks>
/// 상태는 모두 <see cref="Acquire"/>를 처음 부른 스레드(UI)에서 바꾸고, <see cref="Changed"/>도 거기서 알린다.
/// 쓰는 곳이 없으면(위젯 숨김, 설정 창 닫힘) OS 이벤트 구독을 끊는다.
/// </remarks>
public interface IMediaSessionSource : IDisposable
{
    /// <summary>보여 줄 곡이나 세션 목록이 바뀌었을 때 (UI 스레드).</summary>
    event EventHandler? Changed;

    /// <summary>위젯에 보여 줄 곡. 미디어 세션이 하나도 없으면 null.</summary>
    NowPlaying? Current { get; }

    /// <summary>지금 있는 미디어 세션 전부.</summary>
    IReadOnlyList<MediaSessionInfo> Sessions { get; }

    /// <summary>OS의 미디어 제어를 쓸 수 없으면 false.</summary>
    bool IsAvailable { get; }

    /// <summary>쓰기 시작 (위젯이 보이거나 설정 창이 열림). 처음 부르면 세션을 읽기 시작한다.</summary>
    void Acquire();

    /// <summary>그만 쓴다. 쓰는 곳이 모두 그만 쓰면 OS 이벤트 구독을 끊는다.</summary>
    void Release();

    Task PlayPauseAsync();

    Task NextAsync();

    Task PreviousAsync();

    /// <summary>곡의 원하는 위치로 옮긴다 (앱이 허락할 때만, <see cref="NowPlaying.CanSeek"/>).</summary>
    /// <param name="position">곡 처음부터의 위치.</param>
    Task SeekAsync(TimeSpan position);

    /// <summary>다음 앱의 세션을 보여 준다 (여러 앱이 미디어 세션을 갖고 있을 때).</summary>
    void ShowNextSession();
}
