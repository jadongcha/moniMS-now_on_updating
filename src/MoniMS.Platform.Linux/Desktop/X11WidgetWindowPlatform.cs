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

    /// <summary>
    /// 위젯 위에 쌓인 창 하나가 위젯을 통째로 덮으면 true. X11 세션에서만 본다:
    /// Wayland 세션에서는 XWayland 창만 보여서 Wayland 창이 덮어도 알 수 없다.
    /// </summary>
    public bool IsOccluded(nint handle)
    {
        if (handle == 0 || !string.Equals(_sessionType(), "x11", StringComparison.OrdinalIgnoreCase) || Display() is not { } x)
            return false;
        var a = _atoms!;
        if (x.GetFrameRect(handle) is not { } widget)
            return false;
        var stack = x.GetRootWindowList(a.ClientListStacking); // 아래에서 위
        var index = -1;
        for (var i = 0; i < stack.Count; i++)
        {
            if (stack[i] == handle)
                index = i;
        }
        if (index < 0)
            return false;
        for (var i = index + 1; i < stack.Count; i++)
        {
            var window = stack[i];
            // 최소화된 창은 건너뛴다. 다른 데스크톱의 창은 맵되어 있지 않아 사각형이 없다
            if (x.GetAtoms(window, a.State).Contains(a.Hidden))
                continue;
            if (x.GetFrameRect(window) is { } rect && Covers(rect, widget))
                return true;
        }
        return false;
    }

    /// <summary><paramref name="outer"/>가 <paramref name="inner"/>를 통째로 덮는지.</summary>
    internal static bool Covers(X11Rect outer, X11Rect inner) =>
        outer.X <= inner.X && outer.Y <= inner.Y
        && (long)outer.X + outer.Width >= (long)inner.X + inner.Width
        && (long)outer.Y + outer.Height >= (long)inner.Y + inner.Height;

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
        public nint Hidden { get; } = x.InternAtom("_NET_WM_STATE_HIDDEN");
        public nint ClientListStacking { get; } = x.InternAtom("_NET_CLIENT_LIST_STACKING");
    }
}
