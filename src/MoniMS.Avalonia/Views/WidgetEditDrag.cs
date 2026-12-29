using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Views;

/// <summary>
/// 편집 모드의 이동·크기 조절 (ImageWidgetWindow의 코드를 옮긴 것). 안쪽을 끌면 이동, 가장자리(10 DIP)나
/// 오른쪽 아래 모서리(22 DIP)를 끌면 크기 조절. 창의 포인터 처리 메서드가 이 클래스의 OnXxx를 부른다.
/// </summary>
/// <remarks>
/// 크기 조절은 OS에 맡기지 않고 포인터 이벤트로 직접 한다 (리눅스에서도 같은 코드).
/// OS의 크기 조절은 화면 가장자리로 끌 때 반쪽 화면/최대화로 스냅된다 (WPF와 같은 이유).
/// 이동은 OS에 맡기고(BeginMoveDrag) 창 위치가 바뀔 때마다 알린다. Windows에서 BeginMoveDrag는 끌기가 끝나기 전에
/// 돌아오므로 그 시점의 위치는 옮기기 전 위치다. 리눅스도 끝난 시점을 알려 주지 않으므로 위치 변경으로 따라간다.
/// </remarks>
internal sealed class WidgetEditDrag : IDisposable
{
    /// <summary>크기 조절을 잡는 가장자리 폭 / 모서리 크기 (DIP).</summary>
    private const double EdgeSize = 10;
    private const double CornerSize = 22;

    private readonly Window _window;
    private readonly Func<SnapRect, ResizeEdge, int, int, double, SnapRect> _resize;

    /// <summary>방향마다 한 번만 만드는 크기 조절 커서.</summary>
    private readonly Dictionary<StandardCursorType, Cursor> _cursors = [];
    private bool _editMode;

    /// <summary>지금 끌고 있는 변·모서리. null이면 크기 조절 중이 아님.</summary>
    private ResizeEdge? _resizeEdge;
    private PixelPoint _resizeStartCursor;
    private SnapRect _resizeStartRect;

    /// <param name="window">끌 창.</param>
    /// <param name="resize">(시작 사각형, 변, dx, dy, 배율) → 새 사각형 (픽셀).</param>
    public WidgetEditDrag(Window window, Func<SnapRect, ResizeEdge, int, int, double, SnapRect> resize)
    {
        _window = window;
        _resize = resize;
        _window.PositionChanged += OnPositionChanged;
    }

    /// <summary>편집 모드에서 창 위치가 바뀌었거나(끌어 옮기는 중, 스냅 반영) 크기 조절을 마쳤을 때.</summary>
    public event EventHandler? Changed;

    /// <summary>끄면 진행 중인 크기 조절을 끝내고 커서를 지운다.</summary>
    public bool IsEditMode
    {
        get => _editMode;
        set
        {
            if (!value)
            {
                EndResize();
                SetEdgeCursor(null);
            }
            _editMode = value;
        }
    }

    /// <summary>가장자리 위에서 보이는 크기 조절 커서 종류. 안쪽이거나 편집 모드가 아니면 null.</summary>
    public StandardCursorType? EdgeCursor { get; private set; }

    public void OnPressed(PointerPressedEventArgs e)
    {
        if (!_editMode || !e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed)
            return;
        var cursor = ScreenPoint(e);
        if (HitTestEdges(cursor) is { } edge)
        {
            // 놓을 때까지 포인터를 이 창이 받는다
            _resizeEdge = edge;
            _resizeStartCursor = cursor;
            _resizeStartRect = WindowRect();
            e.Pointer.Capture(_window);
            e.Handled = true;
            return;
        }
        // 놓은 위치는 PositionChanged로 알린다 (Windows는 끌기가 끝나기 전에 돌아온다)
        _window.BeginMoveDrag(e);
    }

    public void OnMoved(PointerEventArgs e)
    {
        if (_resizeEdge is { } edge)
        {
            UpdateResize(edge, ScreenPoint(e));
            e.Handled = true;
        }
        else if (_editMode)
        {
            SetEdgeCursor(HitTestEdges(ScreenPoint(e)));
        }
    }

    public void OnReleased(PointerReleasedEventArgs e)
    {
        if (_resizeEdge is null)
            return;
        e.Handled = true;
        EndResize();
    }

    /// <summary>다른 창이 포인터를 가져감 (Esc, 창 전환 등).</summary>
    public void OnCaptureLost() => EndResize();

    /// <summary>커서를 지우고 만든 커서를 해제한다.</summary>
    public void Dispose()
    {
        _window.PositionChanged -= OnPositionChanged;
        _resizeEdge = null;
        EdgeCursor = null;
        _window.Cursor = null;
        foreach (var cursor in _cursors.Values)
            cursor.Dispose();
        _cursors.Clear();
    }

    /// <summary>
    /// 편집 모드에서만: 사용자가 옮긴 것이다 (편집 모드가 아닐 때 옮기는 것은 컨트롤러뿐이다).
    /// 왼쪽·위 변을 끌어 크기를 바꾸는 중에도 위치가 바뀌지만, 그때는 놓을 때(EndResize) 한 번만 알린다.
    /// </summary>
    private void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_editMode && _resizeEdge is null)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>포인터 위치 (화면 픽셀).</summary>
    private PixelPoint ScreenPoint(PointerEventArgs e) => _window.PointToScreen(e.GetPosition(_window));

    /// <summary>창 사각형 (화면 픽셀).</summary>
    private SnapRect WindowRect()
    {
        var scale = _window.RenderScaling;
        var (x, y) = (_window.Position.X, _window.Position.Y);
        return new SnapRect(x, y,
            x + (int)Math.Round(_window.Bounds.Width * scale), y + (int)Math.Round(_window.Bounds.Height * scale));
    }

    /// <summary>점이 창 가장자리 어디에 있는지. 안쪽이면 null.</summary>
    private ResizeEdge? HitTestEdges(PixelPoint point)
    {
        var scale = _window.RenderScaling;
        return WidgetResize.HitTest(WindowRect(), point.X, point.Y,
            (int)Math.Round(EdgeSize * scale), (int)Math.Round(CornerSize * scale));
    }

    private void UpdateResize(ResizeEdge edge, PixelPoint cursor)
    {
        var scale = _window.RenderScaling;
        var r = _resize(_resizeStartRect, edge, cursor.X - _resizeStartCursor.X, cursor.Y - _resizeStartCursor.Y, scale);
        // 오른쪽·아래 변을 끌 때는 위치가 그대로다 (같은 값을 다시 넣어 위치 변경 알림이 오지 않게)
        var position = new PixelPoint(r.Left, r.Top);
        if (_window.Position != position)
            _window.Position = position;
        _window.Width = r.Width / scale;
        _window.Height = r.Height / scale;
    }

    private void EndResize()
    {
        if (_resizeEdge is null)
            return;
        _resizeEdge = null; // 캡처를 놓을 때 오는 PointerCaptureLost에서 다시 들어오지 않도록 먼저
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>편집 모드에서 가장자리 위에 있으면 그 방향의 크기 조절 커서를 보인다.</summary>
    private void SetEdgeCursor(ResizeEdge? edge)
    {
        StandardCursorType? type = edge switch
        {
            ResizeEdge.Left => StandardCursorType.LeftSide,
            ResizeEdge.Right => StandardCursorType.RightSide,
            ResizeEdge.Top => StandardCursorType.TopSide,
            ResizeEdge.Bottom => StandardCursorType.BottomSide,
            ResizeEdge.TopLeft => StandardCursorType.TopLeftCorner,
            ResizeEdge.TopRight => StandardCursorType.TopRightCorner,
            ResizeEdge.BottomLeft => StandardCursorType.BottomLeftCorner,
            ResizeEdge.BottomRight => StandardCursorType.BottomRightCorner,
            _ => null,
        };
        if (type == EdgeCursor)
            return;
        EdgeCursor = type;
        if (type is not { } t)
        {
            _window.Cursor = null;
            return;
        }
        if (!_cursors.TryGetValue(t, out var cursor))
            _cursors[t] = cursor = new Cursor(t);
        _window.Cursor = cursor;
    }
}
