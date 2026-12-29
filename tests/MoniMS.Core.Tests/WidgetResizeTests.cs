using MoniMS.Core.Presets;

namespace MoniMS.Core.Tests;

public class WidgetResizeTests
{
    // 200×100 (비율 2), 왼쪽 위 (100,100)
    private static readonly SnapRect Start = new(100, 100, 300, 200);

    private static SnapRect R(ResizeEdge e, int dx, int dy) => WidgetResize.Rect(Start, e, dx, dy, 2, 48);

    [Fact]
    public void Right_edge_follows_width() =>
        Assert.Equal(new SnapRect(100, 100, 400, 250), R(ResizeEdge.Right, 100, 0));

    [Fact]
    public void Bottom_edge_follows_height() =>
        Assert.Equal(new SnapRect(100, 100, 400, 250), R(ResizeEdge.Bottom, 0, 50));

    [Fact]
    public void Corner_follows_the_bigger_relative_move()
    {
        // 높이 +50(50%)가 너비 +10(5%)보다 크다 -> 높이 150, 너비 300. 오른쪽·아래 변 고정
        var r = R(ResizeEdge.TopLeft, -10, -50);
        Assert.Equal(new SnapRect(0, 50, 300, 200), r);
    }

    [Fact]
    public void Dragging_past_the_opposite_edge_stops_at_min_size()
    {
        var r = R(ResizeEdge.Left, 1000, 0);
        Assert.Equal(48, r.Height);
        Assert.Equal(96, r.Width);
        Assert.Equal(300, r.Right);
    }

    [Theory]
    [InlineData(195, 95, ResizeEdge.BottomRight)]
    [InlineData(185, 85, ResizeEdge.BottomRight)]
    [InlineData(2, 2, ResizeEdge.TopLeft)]
    [InlineData(100, 2, ResizeEdge.Top)]
    [InlineData(2, 50, ResizeEdge.Left)]
    [InlineData(195, 50, ResizeEdge.Right)]
    [InlineData(100, 95, ResizeEdge.Bottom)]
    [InlineData(100, 50, null)]
    public void HitTest_finds_the_edge(int x, int y, ResizeEdge? expected) =>
        Assert.Equal(expected, WidgetResize.HitTest(new SnapRect(0, 0, 200, 100), x, y, 10, 22));

    // 자유 크기 조절: 시작 (100,100,400,300), 최소 260×130
    private static readonly SnapRect FreeStart = new(100, 100, 400, 300);

    private static SnapRect Free(ResizeEdge e, int dx, int dy) => WidgetResize.FreeRect(FreeStart, e, dx, dy, 260, 130);

    [Fact]
    public void FreeRect_right_edge_moves_only_right() =>
        Assert.Equal(new SnapRect(100, 100, 450, 300), Free(ResizeEdge.Right, 50, 0));

    [Fact]
    public void FreeRect_stops_at_the_minimum_keeping_the_opposite_edge() =>
        Assert.Equal(new SnapRect(140, 100, 400, 300), Free(ResizeEdge.Left, 1000, 0));

    [Fact]
    public void FreeRect_corner_moves_both_axes() =>
        Assert.Equal(new SnapRect(90, 80, 400, 300), Free(ResizeEdge.TopLeft, -10, -20));
}
