namespace MoniMS.Avalonia.Services;

/// <summary>트레이 메뉴가 위젯 하나에 대해 알아야 하는 것 (컨트롤러 대신 이것만 보게 해서 메뉴를 시험하기 쉽게 한다).</summary>
/// <param name="IsVisible">위젯이 켜져 있는가 (설정값)</param>
/// <param name="IsAvailable">켤 수 있는가 (사진·폴더를 고르기 전에는 설정 창에서)</param>
/// <param name="IsEditMode">위치·크기 편집 중인가</param>
public sealed record TrayWidget(Func<bool> IsVisible, Func<bool> IsAvailable, Func<bool> IsEditMode,
    Action<bool> SetVisible, Action<bool> SetEditMode);

/// <summary>트레이 메뉴가 다루는 위젯 네 개.</summary>
public sealed record TrayWidgets(TrayWidget Info, TrayWidget Image, TrayWidget Files, TrayWidget Media)
{
    public static TrayWidgets From(InfoWidgetController info, ImageWidgetController image, FileWidgetController files,
        MediaWidgetController media) => new(
        new TrayWidget(() => info.Layout.Visible, () => true, () => info.IsEditMode,
            v => info.Update(l => l.Visible = v), info.SetEditMode),
        new TrayWidget(() => image.Layout.Visible, () => image.Layout.HasImage, () => image.IsEditMode,
            v => image.Update(l => l.Visible = v), image.SetEditMode),
        new TrayWidget(() => files.Layout.Visible, () => files.Layout.HasFolders, () => files.IsEditMode,
            v => files.Update(l => l.Visible = v), files.SetEditMode),
        new TrayWidget(() => media.Layout.Visible, () => true, () => media.IsEditMode,
            v => media.Update(l => l.Visible = v), media.SetEditMode));
}
