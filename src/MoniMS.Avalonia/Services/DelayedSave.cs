using Avalonia.Threading;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 설정 파일 저장을 잠시 미룬다 (위젯을 끄는 동안이나 폴더를 옮겨 다니는 동안 매번 쓰지 않도록).
/// 기다리는 동안 다시 부르면 처음부터 다시 기다리고, 기다림이 끝나면 한 번만 저장한다.
/// </summary>
/// <remarks>타이머는 처음 쓸 때 만든다 (UI 스레드 밖에서 컨트롤러를 만드는 테스트가 있다).</remarks>
internal sealed class DelayedSave(Action save)
{
    private DispatcherTimer? _timer;

    /// <summary>마지막으로 부른 뒤 저장하기까지.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>저장을 기다리는 중인지.</summary>
    public bool IsPending => _timer?.IsEnabled == true;

    /// <summary>저장을 (다시) 예약한다.</summary>
    public void Schedule()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Tick += (_, _) => Flush();
        }
        _timer.Stop();
        _timer.Interval = Delay;
        _timer.Start();
    }

    /// <summary>기다리는 저장이 있으면 지금 한다.</summary>
    public void Flush()
    {
        if (!IsPending)
            return;
        _timer!.Stop();
        save();
    }
}
