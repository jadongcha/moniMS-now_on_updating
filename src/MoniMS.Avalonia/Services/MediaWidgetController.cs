using Avalonia.Media;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 음악 위젯 창의 생명주기와 레이아웃 (WPF MediaWidgetController를 옮긴 것). 현재 레이아웃의 원본은 AppSettings.MediaWidget.
/// 숨겨 두거나 이 OS가 미디어 세션을 지원하지 않으면 창도 띄우지 않고 미디어 세션도 지켜보지 않는다.
/// 설정 파일의 위치·크기는 WPF와 같은 DIP이고, 창 위치(물리 픽셀)와는 WidgetPlacement로만 바꾼다.
/// </summary>
public sealed class MediaWidgetController : WidgetControllerBase<MediaWidgetWindow>, IMediaWidgetHost
{
    /// <summary>첫 실행 때 화면 가장자리와의 간격 (DIP).</summary>
    private const double EdgeMargin = 24;

    // 버튼을 눌러야 하므로 클릭 통과는 아니지만, 키보드는 쓰지 않으므로 눌러도 활성화되지 않는다
    private static readonly WidgetWindowOptions WindowOptions = new(Activatable: false);

    private readonly ISettingsStore _settings;
    private readonly IThemeService _theme;
    private readonly MediaWidgetViewModel _vm;
    private readonly IPlatformCapabilities _capabilities;

    /// <summary>끄는 동안 위치가 계속 바뀌므로 멈춘 뒤 한 번 저장한다.</summary>
    private readonly DelayedSave _moveSave;

    public MediaWidgetController(ISettingsStore settings, IThemeService theme, MediaWidgetViewModel vm,
        IWidgetWindowPlatform platform, IPlatformCapabilities capabilities, ILogger<MediaWidgetController> logger)
        : base(platform, theme, WindowOptions, logger)
    {
        _settings = settings;
        _theme = theme;
        _vm = vm;
        _capabilities = capabilities;
        _moveSave = new DelayedSave(SaveMove);
    }

    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public MediaWidgetLayout Layout => _settings.Current.MediaWidget;

    public bool IsEditMode { get; private set; }

    /// <summary>테스트용: 지금 창.</summary>
    internal MediaWidgetWindow? CurrentWindow => Window;

    public MediaWidgetLayout GetCurrentLayout() => Layout.Clone();

    public void ApplyLayout(MediaWidgetLayout layout) => Commit(layout.Clone());

    /// <summary>현재 레이아웃 일부만 바꿀 때.</summary>
    public void Update(Action<MediaWidgetLayout> change)
    {
        var copy = Layout.Clone();
        change(copy);
        Commit(copy);
    }

    public void SetEditMode(bool enabled)
    {
        if (!enabled)
            _moveSave.Flush(); // 방금 옮긴 위치를 쓰고, 아래 ApplyToWindow도 그 위치에 놓는다
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Commit(MediaWidgetLayout layout)
    {
        _settings.Current.MediaWidget = layout;
        _settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override MediaWidgetWindow CreateWindowCore()
    {
        var window = new MediaWidgetWindow(_vm);
        window.MovedOrResized += OnMovedOrResized;
        return window;
    }

    /// <summary>WPF와 같은 순서: 숨기기 → 크기 → 위치 → 모양·편집 표시 → 음량 대상 → 보이기 → 미디어 지켜보기.</summary>
    protected override void ApplyToWindow()
    {
        if (!IsInitialized)
            return;
        var layout = Layout;
        if (!layout.Visible || !_capabilities.SupportsMediaSessions)
        {
            Window?.Hide();
            _vm.SetActive(false);
            return;
        }

        var w = EnsureWindow();
        _vm.IsCovered = Host!.IsOccluded;
        w.Width = Math.Max(MediaWidgetLayout.MinWidth, layout.Width);
        w.Height = Math.Max(MediaWidgetLayout.MinHeight, layout.Height);
        if (double.IsNaN(layout.Left) || double.IsNaN(layout.Top))
        {
            // 처음: 주 화면 작업 영역 오른쪽 아래 (정보 위젯은 오른쪽 위에 있으므로), DIP
            var primary = WidgetPlacement.Primary(CurrentScreens());
            var work = primary.WorkArea;
            layout.Left = work.Right / primary.Scale - w.Width - EdgeMargin;
            layout.Top = work.Bottom / primary.Scale - w.Height - EdgeMargin;
            _settings.Save();
        }
        // 모니터 구성이 바뀌어 화면 밖으로 나가는 경우 방지
        PlaceWindow(layout.Left, layout.Top);

        var accent = ColorPickerViewModel.IsValidHex(layout.AccentColor) ? Rgb.Parse(layout.AccentColor!) : _theme.GetAccentColor();
        w.ApplyStyle(layout.Style, Color.FromRgb(accent.R, accent.G, accent.B), layout.Opacity);
        w.SetEditMode(IsEditMode);
        _vm.SetVolumeTarget(layout.VolumeTarget);
        if (!w.IsVisible)
            w.Show();
        _vm.SetActive(true);
    }

    /// <summary>창이 사라졌다 (닫힘, 다시 만들려고 뗌, 컨트롤러 끝). 새 창이 생길 때까지 미디어를 지켜보지 않는다.</summary>
    protected override void OnWindowGone()
    {
        _vm.IsCovered = null;
        _vm.SetActive(false);
    }

    /// <summary>
    /// 편집 모드에서 옮기거나(끄는 동안 여러 번) 크기를 바꿨다: 레이아웃은 바로 고치고(WPF와 같은 DIP),
    /// 설정 파일은 멈춘 뒤 한 번 쓴다. 우리가 창을 놓는 중이면 무시한다.
    /// </summary>
    private void OnMovedOrResized(object? sender, EventArgs e)
    {
        if (IsPlacing || Window is not { } window)
            return;
        var (left, top) = WidgetPlacement.ToDips(window.Position.X, window.Position.Y, CurrentScreens());
        var l = Layout;
        l.Left = left;
        l.Top = top;
        l.Width = Math.Max(MediaWidgetLayout.MinWidth, window.Width);
        l.Height = Math.Max(MediaWidgetLayout.MinHeight, window.Height);
        _moveSave.Schedule();
    }

    /// <summary>옮긴 위치·크기를 설정 파일에 쓴다.</summary>
    private void SaveMove()
    {
        _settings.Save();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    public override void Dispose()
    {
        _moveSave.Flush(); // 아직 쓰지 않은 이동
        base.Dispose();
        _vm.Dispose();
    }
}
