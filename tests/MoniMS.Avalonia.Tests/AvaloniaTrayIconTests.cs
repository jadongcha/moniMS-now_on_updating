using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Tests;

/// <summary>리눅스 트레이 아이콘. 실제 아이콘(Show)은 만들지 않고 메뉴 변환과 알림·정리만 본다.</summary>
public class AvaloniaTrayIconTests
{
    [AvaloniaFact]
    public void Fill_converts_the_tray_menu_items()
    {
        var clicked = 0;
        var subClicked = 0;
        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem("old")); // 다시 만들 때 예전 항목은 지운다

        AvaloniaTrayIcon.Fill(menu,
        [
            new TrayMenuItem("MoniMS", IsEnabled: false, IsBold: true),
            TrayMenuItem.Separator,
            new TrayMenuItem("Apply preset", Children: [new TrayMenuItem("A & B", () => subClicked++, IsChecked: true)]),
            new TrayMenuItem("Exit", () => clicked++),
        ]);

        Assert.Equal(4, menu.Items.Count);
        var header = Assert.IsType<NativeMenuItem>(menu.Items[0]);
        Assert.Equal("MoniMS", header.Header);
        Assert.False(header.IsEnabled);
        Assert.IsType<NativeMenuItemSeparator>(menu.Items[1]);

        var apply = Assert.IsType<NativeMenuItem>(menu.Items[2]);
        var preset = Assert.IsType<NativeMenuItem>(Assert.Single(apply.Menu!.Items));
        Assert.Equal("A & B", preset.Header);
        Assert.True(preset.IsChecked);
        Assert.Equal(MenuItemToggleType.CheckBox, preset.ToggleType);

        var exit = Assert.IsType<NativeMenuItem>(menu.Items[3]);
        Assert.Equal(MenuItemToggleType.None, exit.ToggleType);
        ((INativeMenuItemExporterEventsImplBridge)exit).RaiseClicked();
        ((INativeMenuItemExporterEventsImplBridge)preset).RaiseClicked();
        Assert.Equal(1, clicked);
        Assert.Equal(1, subClicked);
    }

    [AvaloniaFact]
    public void Notify_only_logs_and_dispose_without_show_is_safe()
    {
        var log = new ListLogger<AvaloniaTrayIcon>();
        var icon = new AvaloniaTrayIcon(log);

        icon.Notify("Title", "Message", warning: true);
        icon.Dispose();
        icon.Dispose();

        Assert.Equal([LogLevel.Information], log.Entries.Select(e => e.Level));
    }
}
