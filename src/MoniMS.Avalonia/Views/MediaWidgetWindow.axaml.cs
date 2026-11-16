using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Views;

/// <summary>
/// 음악 위젯 창 (WPF MediaWidgetWindow를 옮긴 것): 앨범 아트 · 곡 정보 · 진행 막대 · 이전/재생/다음 · 음량.
/// 버튼은 언제나 누를 수 있다 (클릭 통과 아님, 키보드는 받지 않음). 위에서 휠을 굴리면 음량.
/// 편집 모드에서는 안을 끌면 이동, 가장자리를 끌면 크기 조절 (파일 위젯과 같은 방식, 비율은 자유).
/// 위치·크기·OS 창 기능은 MediaWidgetController가 정한다.
/// </summary>
// _drag는 창이 닫힐 때(Closed) 해제한다. 창 자체는 IDisposable이 아니다.
#pragma warning disable CA1001
public partial class MediaWidgetWindow : Window
#pragma warning restore CA1001
{
    /// <summary>표시할 내용. 디자이너/런타임 로더용 기본 생성자에서는 null.</summary>
    private MediaWidgetViewModel? _vm;

    /// <summary>편집 모드의 이동·크기 조절 (비율은 자유, 최소 크기만 지킨다).</summary>
    private readonly WidgetEditDrag _drag;

    private bool _editMode;
    private (WidgetStyle, Color, double)? _appliedStyle;

    public MediaWidgetWindow()
    {
        InitializeComponent();
        _drag = new WidgetEditDrag(this, (start, edge, dx, dy, scale) =>
            WidgetResize.FreeRect(start, edge, dx, dy,
                (int)Math.Ceiling(MediaWidgetLayout.MinWidth * scale), (int)Math.Ceiling(MediaWidgetLayout.MinHeight * scale)));
        _drag.Changed += (_, _) => MovedOrResized?.Invoke(this, EventArgs.Empty);
        // 볼륨 믹서나 키보드로 바꾼 음량을 손대기 전에 다시 읽는다
        PointerEntered += (_, _) => _vm?.RefreshVolume();
        // 시간 막대를 누르고 있는 동안은 옮기지 않고, 놓을 때 한 번 옮긴다.
        // 슬라이더가 누름·놓음을 처리하기 전에 알아야 하므로 터널링으로 듣는다.
        SeekBar.AddHandler(PointerPressedEvent, (_, _) => _vm?.BeginSeek(), RoutingStrategies.Tunnel, handledEventsToo: true);
        SeekBar.AddHandler(PointerReleasedEvent, (_, _) => _vm?.EndSeek(), RoutingStrategies.Tunnel, handledEventsToo: true);
        SeekBar.AddHandler(PointerCaptureLostEvent, (_, _) => _vm?.EndSeek(), RoutingStrategies.Tunnel, handledEventsToo: true);
        Closed += (_, _) => _drag.Dispose();
    }

    public MediaWidgetWindow(MediaWidgetViewModel vm) : this()
    {
        _vm = vm;
        DataContext = vm;
    }

    /// <summary>편집 모드에서 창이 옮겨졌거나(끄는 동안 여러 번) 크기 조절을 마쳤을 때.</summary>
    public event EventHandler? MovedOrResized;

    /// <param name="backgroundOpacity">배경만의 불투명도. 글자·버튼은 그대로.</param>
    public void ApplyStyle(WidgetStyle style, Color accent, double backgroundOpacity)
    {
        // 강조색 변경 알림은 자주 오는데 대부분 위젯과 상관없다. 같으면 다시 그리지 않는다.
        if (_appliedStyle == (style, accent, backgroundOpacity))
            return;
        _appliedStyle = (style, accent, backgroundOpacity);
        // 배경/테두리는 "불투명도 100%일 때"의 색. 유리 스타일은 100%여도 반투명. (파일 위젯과 같은 색)
        var (bg, border, text, subtle, hover, pressed, track) = style switch
        {
            WidgetStyle.Light => ("#FFF9FAFB", "#1F000000", "#FF1A1A1A", "#FF5F6672", "#0C000000", "#18000000", "#22000000"),
            WidgetStyle.Glass => ("#66000000", "#40FFFFFF", "#FFFFFFFF", "#FFD6DCE5", "#1AFFFFFF", "#2AFFFFFF", "#40FFFFFF"),
            _ => ("#FF1F2023", "#33FFFFFF", "#FFF3F4F6", "#FF9AA1AC", "#12FFFFFF", "#20FFFFFF", "#33FFFFFF"),
        };
        var opacity = Math.Clamp(backgroundOpacity, 0, 1);

        // 완전히 투명한 픽셀은 클릭이 바탕화면으로 빠져나가므로 아주 조금은 남긴다 (눈에는 안 보임)
        WidgetBrushes.Set(this, "MwBackground", WidgetBrushes.CardBackground(bg, opacity));
        WidgetBrushes.Set(this, "MwBorder", WidgetBrushes.CardBorder(border, opacity));
        WidgetBrushes.Set(this, "MwText", Color.Parse(text));
        WidgetBrushes.Set(this, "MwSubtle", Color.Parse(subtle));
        WidgetBrushes.Set(this, "MwHover", Color.Parse(hover));
        WidgetBrushes.Set(this, "MwPressed", Color.Parse(pressed));
        WidgetBrushes.Set(this, "MwTrack", Color.Parse(track));
        WidgetBrushes.Set(this, "MwArtBackground", Color.Parse(hover));
        WidgetBrushes.Set(this, "MwAccent", accent);
        // 강조색 위 글자: 밝은 강조색이면 검정
        var luminance = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255;
        WidgetBrushes.Set(this, "MwOnAccent", luminance > 0.7 ? Colors.Black : Colors.White);
    }

    public void SetEditMode(bool enabled)
    {
        _drag.IsEditMode = enabled; // 끄면 진행 중인 크기 조절도 끝낸다
        _editMode = enabled;
        EditOverlay.IsVisible = enabled;
    }

    /// <summary>위젯 위에서 휠을 굴리면 음량 (한 칸에 2).</summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_editMode || e.Delta.Y == 0)
            return;
        var notches = Math.Max(1, (int)Math.Round(Math.Abs(e.Delta.Y)));
        _vm?.NudgeVolume(Math.Sign(e.Delta.Y) * notches);
        e.Handled = true;
    }

    // ---------------- 이동·크기 조절 (편집 모드) ----------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag.OnPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _drag.OnMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag.OnReleased(e);
        _vm?.EndSeek(); // 막대 밖에서 놓아도 끝낸다 (이미 끝났으면 아무 일도 없다)
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag.OnCaptureLost();
    }
}
