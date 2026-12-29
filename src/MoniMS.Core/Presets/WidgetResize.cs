namespace MoniMS.Core.Presets;

/// <summary>크기를 조절하는 변·모서리. 값은 Win32 WMSZ_*와 같다.</summary>
public enum ResizeEdge { Left = 1, Right, Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight }

/// <summary>이미지 위젯 크기 조절 계산 (WPF ImageWidgetWindow의 규칙을 그대로 옮김).</summary>
public static class WidgetResize
{
    /// <summary>
    /// 끌기 시작한 사각형(start)과 마우스 이동량으로 새 사각형 (픽셀, 이미지 비율 유지).
    /// 좌·우 변은 너비, 위·아래 변은 높이를 따르고, 모서리는 가로·세로 중 더 많이 움직인 쪽을 따른다.
    /// 끄는 쪽의 반대 변은 제자리에 있고, 짧은 쪽은 minSide보다 작아지지 않는다.
    /// </summary>
    public static SnapRect Rect(SnapRect start, ResizeEdge edge, int dx, int dy, double aspect, double minSide)
    {
        bool left = edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft;
        bool right = edge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight;
        bool top = edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight;
        bool bottom = edge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight;
        double w = Math.Max(1, start.Width), h = Math.Max(1, start.Height);
        var wantW = w + (right ? dx : left ? -dx : 0);
        var wantH = h + (bottom ? dy : top ? -dy : 0);

        double width;
        if (!left && !right)
            width = wantH * aspect;
        else if (!top && !bottom)
            width = wantW;
        else
            width = Math.Abs(wantW - w) / w >= Math.Abs(wantH - h) / h ? wantW : wantH * aspect;

        // 짧은 쪽이 minSide가 되는 너비보다 작아지지 않게 (반대쪽 변을 넘어 끌어 음수가 돼도)
        width = Math.Max(width, Math.Max(minSide, minSide * aspect));
        int newW = (int)Math.Round(width), newH = (int)Math.Round(width / aspect);
        var l = left ? start.Right - newW : start.Left;
        var t = top ? start.Bottom - newH : start.Top;
        return new SnapRect(l, t, l + newW, t + newH);
    }

    /// <summary>
    /// 비율을 지키지 않는 자유 크기 조절 (WPF MediaWidgetWindow.ResizeRect와 같은 규칙).
    /// 끄는 변만 움직이고 반대 변은 제자리에 있으며, 너비·높이는 최소값보다 작아지지 않는다.
    /// </summary>
    public static SnapRect FreeRect(SnapRect start, ResizeEdge edge, int dx, int dy, int minWidth, int minHeight)
    {
        bool left = edge is ResizeEdge.Left or ResizeEdge.TopLeft or ResizeEdge.BottomLeft;
        bool right = edge is ResizeEdge.Right or ResizeEdge.TopRight or ResizeEdge.BottomRight;
        bool top = edge is ResizeEdge.Top or ResizeEdge.TopLeft or ResizeEdge.TopRight;
        bool bottom = edge is ResizeEdge.Bottom or ResizeEdge.BottomLeft or ResizeEdge.BottomRight;
        var (l, t, r, b) = (start.Left, start.Top, start.Right, start.Bottom);
        if (left)
            l = Math.Min(start.Left + dx, start.Right - minWidth);
        if (right)
            r = Math.Max(start.Right + dx, start.Left + minWidth);
        if (top)
            t = Math.Min(start.Top + dy, start.Bottom - minHeight);
        if (bottom)
            b = Math.Max(start.Bottom + dy, start.Top + minHeight);
        return new SnapRect(l, t, r, b);
    }

    /// <summary>
    /// 점 (x, y)가 창 가장자리 어디에 있는지. 오른쪽 아래 corner×corner가 먼저,
    /// 그다음 edge 폭의 변·모서리. 안쪽이면 null.
    /// </summary>
    public static ResizeEdge? HitTest(SnapRect window, int x, int y, int edge, int corner)
    {
        if (x >= window.Right - corner && y >= window.Bottom - corner)
            return ResizeEdge.BottomRight;
        bool left = x < window.Left + edge, right = x >= window.Right - edge;
        bool top = y < window.Top + edge, bottom = y >= window.Bottom - edge;
        return (top, bottom, left, right) switch
        {
            (true, _, true, _) => ResizeEdge.TopLeft,
            (true, _, _, true) => ResizeEdge.TopRight,
            (_, true, true, _) => ResizeEdge.BottomLeft,
            (_, true, _, true) => ResizeEdge.BottomRight,
            (true, _, _, _) => ResizeEdge.Top,
            (_, true, _, _) => ResizeEdge.Bottom,
            (_, _, true, _) => ResizeEdge.Left,
            (_, _, _, true) => ResizeEdge.Right,
            _ => null,
        };
    }
}
