using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace MoniMS.Avalonia.Controls;

/// <summary>
/// 글자 테두리(외곽선)를 그릴 수 있는 텍스트. TextBlock은 외곽선을 지원하지 않아서
/// 글자를 도형(Geometry)으로 바꾼 뒤 테두리 → 채우기 순서로 직접 그린다.
/// 그림자(번짐)와 달리 가장자리가 선명하다.
/// </summary>
public sealed class OutlinedText : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<OutlinedText, string?>(nameof(Text), "");

    // 글꼴/색은 TextBlock처럼 부모(창)에서 상속받는다
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<OutlinedText>();

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<OutlinedText>();

    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<OutlinedText>();

    public static readonly StyledProperty<FontWeight> FontWeightProperty =
        TextElement.FontWeightProperty.AddOwner<OutlinedText>();

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<OutlinedText, IBrush?>(nameof(Stroke));

    /// <summary>글자 바깥쪽 테두리 두께(px). 0이면 테두리 없음.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<OutlinedText, double>(nameof(StrokeThickness), 0.0);

    public static readonly StyledProperty<TextTrimming> TextTrimmingProperty =
        AvaloniaProperty.Register<OutlinedText, TextTrimming>(nameof(TextTrimming), TextTrimming.None);

    private FormattedText? _formatted;

    static OutlinedText()
    {
        AffectsMeasure<OutlinedText>(TextProperty, FontFamilyProperty, FontSizeProperty, FontWeightProperty, TextTrimmingProperty);
        AffectsRender<OutlinedText>(ForegroundProperty, StrokeProperty, StrokeThicknessProperty,
            TextProperty, FontFamilyProperty, FontSizeProperty, FontWeightProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public FontFamily FontFamily { get => GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontWeight FontWeight { get => GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public TextTrimming TextTrimming { get => GetValue(TextTrimmingProperty); set => SetValue(TextTrimmingProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var text = Text ?? "";
        _formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Foreground)
        {
            Trimming = TextTrimming,
        };
        if (!double.IsInfinity(availableSize.Width) && availableSize.Width > 0)
            _formatted.MaxTextWidth = availableSize.Width;
        if (TextTrimming != TextTrimming.None && !text.Contains('\n'))
            _formatted.MaxLineCount = 1;

        return new Size(Math.Min(_formatted.WidthIncludingTrailingWhitespace, availableSize.Width), _formatted.Height);
    }

    public override void Render(DrawingContext context)
    {
        if (_formatted is null || string.IsNullOrEmpty(Text))
            return;

        // 글자색이 바뀌어도 다시 재지 않도록 그릴 때 붓을 갈아 끼운다
        if (Foreground is { } brush)
            _formatted.SetForegroundBrush(brush);
        if (Stroke is null || StrokeThickness <= 0)
        {
            context.DrawText(_formatted, new Point(0, 0)); // 테두리 없으면 일반 텍스트 렌더링(가장 선명)
            return;
        }

        var geometry = _formatted.BuildGeometry(new Point(0, 0));
        if (geometry is null)
            return;
        // 펜은 경로 중심선 기준이라 두께를 2배로 그리고 그 위에 글자를 채우면 바깥쪽 테두리만 남는다
        var pen = new Pen(Stroke, StrokeThickness * 2, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, pen, geometry);
        context.DrawGeometry(Foreground, null, geometry);
    }
}
