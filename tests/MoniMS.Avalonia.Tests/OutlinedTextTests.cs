using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MoniMS.Avalonia.Controls;

namespace MoniMS.Avalonia.Tests;

public class OutlinedTextTests
{
    [AvaloniaFact]
    public void Measures_text_with_the_inherited_font()
    {
        var text = new OutlinedText { Text = "Hello" };
        var parent = new StackPanel { Children = { text } };
        TextElement.SetFontSize(parent, 20);

        parent.Measure(Size.Infinity);

        Assert.True(text.DesiredSize.Height > 20);
    }

    [AvaloniaFact]
    public void Trimming_keeps_a_single_line()
    {
        var one = new OutlinedText { Text = "Hello", FontSize = 16 };
        one.Measure(Size.Infinity);
        var text = new OutlinedText
        {
            Text = "A very long sentence that cannot possibly fit into fifty pixels",
            FontSize = 16,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        text.Measure(new Size(50, double.PositiveInfinity));

        Assert.Equal(one.DesiredSize.Height, text.DesiredSize.Height, 1);
        Assert.True(text.DesiredSize.Width <= 50);
    }

    [AvaloniaFact]
    public void Outline_adds_pixels_around_the_glyphs()
    {
        var plain = CountOpaque(0);
        var outlined = CountOpaque(2);

        Assert.True(plain > 0);
        Assert.True(outlined > plain);
    }

    [AvaloniaFact]
    public void Null_or_empty_text_draws_nothing()
    {
        Assert.Equal(0, CountOpaque(2, ""));
        Assert.Equal(0, CountOpaque(2, null));
    }

    [AvaloniaFact]
    public void Text_change_remeasures()
    {
        var text = new OutlinedText { Text = "Hi", FontSize = 16 };
        text.Measure(Size.Infinity);
        var before = text.DesiredSize.Width;

        text.Text = "Hello, a much longer text";
        Assert.False(text.IsMeasureValid);
        text.Measure(Size.Infinity);

        Assert.True(text.DesiredSize.Width > before);
    }

    // 투명 배경에 흰 글자(+검은 외곽선)를 그려 투명하지 않은 픽셀 수를 센다
    private static int CountOpaque(double thickness, string? value = "Wi")
    {
        var text = new OutlinedText
        {
            Text = value,
            FontSize = 40,
            Foreground = Brushes.White,
            Stroke = Brushes.Black,
            StrokeThickness = thickness,
            Margin = new Thickness(6),
        };
        text.Measure(new Size(200, 100));
        text.Arrange(new Rect(0, 0, 200, 100));
        using var bitmap = new RenderTargetBitmap(new PixelSize(200, 100));
        bitmap.Render(text);

        var stride = 200 * 4;
        var buffer = new byte[stride * 100];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, 200, 100), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var count = 0;
        for (var i = 3; i < buffer.Length; i += 4)
            if (buffer[i] > 0)
                count++;
        return count;
    }
}
