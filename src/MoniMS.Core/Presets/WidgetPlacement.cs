namespace MoniMS.Core.Presets;

/// <summary>화면 하나 (모두 물리 픽셀). Scale은 1.0 = 100%.</summary>
public readonly record struct ScreenArea(SnapRect Bounds, SnapRect WorkArea, double Scale, bool IsPrimary);

/// <summary>
/// 위젯 위치 변환: 설정 파일에는 WPF와 같은 DIP로 저장하고, Avalonia 창 위치는 물리 픽셀이다.
/// 둘 사이를 화면 배율로 바꾼다. 화면 목록이 비어 있으면 1920×1080 @100% 주 화면으로 본다.
/// </summary>
public static class WidgetPlacement
{
    private static readonly ScreenArea Fallback =
        new(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1080), 1, true);

    /// <summary>주 화면. IsPrimary인 화면, 없으면 첫째, 목록이 비었으면 1080p 기본값.</summary>
    public static ScreenArea Primary(IReadOnlyList<ScreenArea> screens)
    {
        foreach (var s in screens)
            if (s.IsPrimary)
                return s;
        return screens.Count > 0 ? screens[0] : Fallback;
    }

    /// <summary>
    /// WPF(PerMonitorV2)의 DIP 좌표를 픽셀로. 화면마다 (left*Scale, top*Scale)이 그 화면 Bounds 안인지 보고
    /// 처음 맞는 화면의 배율을 쓴다. 어느 화면에도 없으면 주 화면 배율.
    /// </summary>
    public static (int X, int Y) ToPixels(double left, double top, IReadOnlyList<ScreenArea> screens)
    {
        var scale = Primary(screens).Scale;
        foreach (var s in screens)
        {
            double px = left * s.Scale, py = top * s.Scale;
            if (px >= s.Bounds.Left && px < s.Bounds.Right && py >= s.Bounds.Top && py < s.Bounds.Bottom)
            {
                scale = s.Scale;
                break;
            }
        }
        return ((int)Math.Round(left * scale), (int)Math.Round(top * scale));
    }

    /// <summary>픽셀 좌표를 DIP로. 점이 든 화면(없으면 주 화면)의 배율로 나눈다.</summary>
    public static (double Left, double Top) ToDips(int x, int y, IReadOnlyList<ScreenArea> screens)
    {
        var scale = Primary(screens).Scale;
        foreach (var s in screens)
        {
            if (x >= s.Bounds.Left && x < s.Bounds.Right && y >= s.Bounds.Top && y < s.Bounds.Bottom)
            {
                scale = s.Scale;
                break;
            }
        }
        return (x / scale, y / scale);
    }

    /// <summary>
    /// 가상 화면(모든 Bounds를 합친 사각형) 안으로. 왼쪽·위는 가장자리까지,
    /// 오른쪽·아래는 <paramref name="keepVisible"/> 픽셀이 남게 한다 (WPF의 Math.Clamp와 같은 규칙).
    /// </summary>
    public static (int X, int Y) Clamp(int x, int y, IReadOnlyList<ScreenArea> screens, int keepVisible)
    {
        var list = screens.Count > 0 ? screens : new[] { Fallback };
        int l = list.Min(s => s.Bounds.Left), t = list.Min(s => s.Bounds.Top);
        int r = list.Max(s => s.Bounds.Right), b = list.Max(s => s.Bounds.Bottom);
        // 가상 화면이 keepVisible보다 작아도 Math.Clamp가 예외를 던지지 않게
        return (Math.Clamp(x, l, Math.Max(l, r - keepVisible)), Math.Clamp(y, t, Math.Max(t, b - keepVisible)));
    }
}
