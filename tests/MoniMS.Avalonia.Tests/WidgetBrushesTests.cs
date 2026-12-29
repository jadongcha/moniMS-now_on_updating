using Avalonia.Media;
using MoniMS.Avalonia.Views;

namespace MoniMS.Avalonia.Tests;

public sealed class WidgetBrushesTests
{
    [Fact]
    public void Fully_transparent_card_keeps_alpha_one()
    {
        var color = WidgetBrushes.CardBackground("#FF1F2023", 0);

        Assert.Equal(1, color.A);
        Assert.Equal((0x1F, 0x20, 0x23), (color.R, color.G, color.B));
    }

    [Fact]
    public void Card_background_scales_alpha_by_opacity()
    {
        Assert.Equal(0x80, WidgetBrushes.CardBackground("#FF1F2023", 0.5).A);
    }

    [Fact]
    public void Card_border_never_fades_below_30_percent()
    {
        Assert.Equal(0x3C, WidgetBrushes.CardBorder("#C8FFFFFF", 0).A); // 200 * 0.3
        Assert.Equal(0xC8, WidgetBrushes.CardBorder("#C8FFFFFF", 1).A);
        Assert.Equal(0x8C, WidgetBrushes.CardBorder("#C8FFFFFF", 0.7).A); // 200 * 0.7
    }

    [Fact]
    public void ScaleAlpha_clamps_to_a_byte()
    {
        Assert.Equal(0xFF, WidgetBrushes.ScaleAlpha(Color.FromArgb(0xC0, 1, 2, 3), 5).A);
        Assert.Equal(0, WidgetBrushes.ScaleAlpha(Color.FromArgb(0xC0, 1, 2, 3), -1).A);
    }
}
