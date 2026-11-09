using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace MoniMS.Avalonia.Views;

/// <summary>위젯 창이 공통으로 쓰는 색 계산과 창 리소스 브러시 설정.</summary>
internal static class WidgetBrushes
{
    /// <summary>알파에 factor를 곱한다 (0~255로 맞춤).</summary>
    public static Color ScaleAlpha(Color c, double factor) =>
        Color.FromArgb((byte)Math.Clamp(Math.Round(c.A * factor), 0, 255), c.R, c.G, c.B);

    /// <summary>카드 배경. 알파가 0이 되면 1로 올린다 (완전 투명한 픽셀은 마우스가 통과하므로, WPF 규칙).</summary>
    public static Color CardBackground(string hex, double opacity)
    {
        var color = ScaleAlpha(Color.Parse(hex), opacity);
        return color.A == 0 ? Color.FromArgb(1, color.R, color.G, color.B) : color;
    }

    /// <summary>카드 테두리. 배경이 아무리 투명해도 30% 밑으로는 흐려지지 않는다.</summary>
    public static Color CardBorder(string hex, double opacity) =>
        ScaleAlpha(Color.Parse(hex), Math.Max(opacity, 0.3));

    /// <summary>창 리소스에 단색 브러시를 넣는다 (DynamicResource로 읽는 쪽이 바로 바뀐다).</summary>
    public static void Set(Window window, string key, Color color) =>
        window.Resources[key] = new ImmutableSolidColorBrush(color);
}
