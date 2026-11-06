using Microsoft.Extensions.Logging;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 정보 위젯의 레이아웃 상태. 현재 레이아웃의 원본은 항상 AppSettings.Widget.
/// 이번 세션에는 창이 없어서 저장과 알림만 한다 (창 적용은 세션 2에서 ApplyToWindow를 채운다).
/// </summary>
public sealed class InfoWidgetController(ISettingsStore settings, ILogger<InfoWidgetController> logger) : IWidgetLayoutHost
{
    /// <summary>레이아웃이 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public WidgetLayout Layout => settings.Current.Widget;

    public bool IsEditMode { get; private set; }

    public WidgetLayout GetCurrentLayout() => Layout.Clone();

    public void ApplyLayout(WidgetLayout layout)
    {
        layout = layout.Clone();
        layout.UpgradeLegacySize(); // 예전 기본 너비로 저장된 프리셋도 지금 너비로
        settings.Current.Widget = layout;
        settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>현재 레이아웃 일부만 바꿀 때.</summary>
    public void Update(Action<WidgetLayout> change)
    {
        var copy = Layout.Clone();
        change(copy);
        ApplyLayout(copy);
    }

    public void SetEditMode(bool enabled)
    {
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>위젯 창에 레이아웃을 반영한다. 창은 세션 2에서 생긴다.</summary>
    private void ApplyToWindow()
    {
        logger.LogDebug("Info widget layout changed (no window yet)");
    }
}
