using Microsoft.Extensions.Logging;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 음악 위젯의 레이아웃 상태. 현재 레이아웃의 원본은 AppSettings.MediaWidget.
/// 이번 세션에는 창이 없어서 저장과 알림만 한다 (창 적용은 세션 3에서 채운다).
/// </summary>
public sealed class MediaWidgetController(ISettingsStore settings, ILogger<MediaWidgetController> logger) : IMediaWidgetHost
{
    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public MediaWidgetLayout Layout => settings.Current.MediaWidget;

    public bool IsEditMode { get; private set; }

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
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Commit(MediaWidgetLayout layout)
    {
        settings.Current.MediaWidget = layout;
        settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>위젯 창에 레이아웃을 반영한다. 창은 세션 3에서 생긴다.</summary>
    private void ApplyToWindow()
    {
        logger.LogDebug("Media widget layout changed (no window yet)");
    }
}
