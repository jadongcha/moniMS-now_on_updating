using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Core.Desktop;

namespace MoniMS.Platform.Linux.Desktop;

/// <summary>
/// 리눅스 위젯 창 (X11, Wayland 세션에서는 XWayland). 창을 다른 창 아래·모든 데스크톱에 두고 작업 표시줄에서 숨기며,
/// 입력 영역을 비워 클릭이 통과하게 한다. 앱이 넘기는 핸들은 Avalonia X11 창의 XID다.
/// X11을 못 쓰면 아무것도 하지 않는다 (위젯은 일반 창으로 남는다).
/// </summary>
public sealed class X11WidgetWindowPlatform : IWidgetWindowPlatform
{
    private readonly Func<IX11Display?> _open;
    private readonly Func<string?> _sessionType;
    private readonly Dictionary<nint, bool> _clickThrough = [];
    private bool _opened;
    private IX11Display? _x;
    private Atoms? _atoms;

    public X11WidgetWindowPlatform(ILogger<X11WidgetWindowPlatform>? logger = null)
        : this(() => X11Display.TryOpen(logger ?? (ILogger)NullLogger.Instance),
            () => Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"))
    {
    }

    internal X11WidgetWindowPlatform(Func<IX11Display?> open, Func<string?> sessionType)
    {
        _open = open;
        _sessionType = sessionType;
    }

    // 리눅스는 화면 잠금·셸 재시작을 알리지 않는다 (plasmashell이 다시 떠도 위젯 창은 그대로다)
    public event EventHandler? DesktopRestarted
    {
        add { }
        remove { }
    }

    public event EventHandler<bool>? SessionLockChanged
    {
        add { }
        remove { }
    }

    public void Apply(nint handle, WidgetWindowOptions options)
    {
        if (handle == 0 || Display() is not { } x)
            return;
        var a = _atoms!;
        // 창 관리자가 아직 관리하기 전이면 속성을 읽고, 이미 관리 중이면 메시지를 따른다 (Opened 직후의 경쟁 대비)
        x.AppendAtoms(handle, a.State, [a.Below, a.Sticky, a.SkipTaskbar, a.SkipPager]);
        x.SendNetWmState(handle, true, a.Below, a.Sticky);
        x.SendNetWmState(handle, true, a.SkipTaskbar, a.SkipPager);
        if (_clickThrough.TryGetValue(handle, out var enabled) && enabled)
            x.SetInputShapeEmpty(handle);
        x.Flush();
    }

    public void SetClickThrough(nint handle, bool enabled)
    {
        if (handle == 0 || Display() is not { } x)
            return;
        _clickThrough[handle] = enabled;
        if (enabled)
            x.SetInputShapeEmpty(handle);
        else
            x.ResetInputShape(handle);
        x.Flush();
    }

    /// <summary>X11은 창 메시지를 앱이 받지 않는다 (Windows 전용).</summary>
    public nint? ProcessMessage(nint handle, uint message, nint wParam, nint lParam) => null;

    public bool IsOccluded(nint handle) => false;

    public void Forget(nint handle) => _clickThrough.Remove(handle);

    /// <summary>처음 쓸 때 한 번만 연결한다. 못 열면 null을 기억한다.</summary>
    private IX11Display? Display()
    {
        if (!_opened)
        {
            _opened = true;
            _x = _open();
            if (_x is not null)
                _atoms = new Atoms(_x);
        }
        return _x;
    }

    private sealed class Atoms(IX11Display x)
    {
        public nint State { get; } = x.InternAtom("_NET_WM_STATE");
        public nint Below { get; } = x.InternAtom("_NET_WM_STATE_BELOW");
        public nint Sticky { get; } = x.InternAtom("_NET_WM_STATE_STICKY");
        public nint SkipTaskbar { get; } = x.InternAtom("_NET_WM_STATE_SKIP_TASKBAR");
        public nint SkipPager { get; } = x.InternAtom("_NET_WM_STATE_SKIP_PAGER");
    }
}
