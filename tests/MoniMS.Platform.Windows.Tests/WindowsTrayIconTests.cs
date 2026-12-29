using MoniMS.Core.Tray;
using MoniMS.Platform.Windows.Tray;

namespace MoniMS.Platform.Windows.Tests;

/// <summary>
/// Win32 트레이 아이콘. 실제 트레이 아이콘·알림이 사용자 화면에 뜨지 않도록 Show와 Notify는 부르지 않는다 (수동 확인).
/// </summary>
public class WindowsTrayIconTests
{
    private static byte[] IcoBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Assets", "moniMS.ico"));

    [Fact]
    public void EscapeMenuText_doubles_ampersands()
    {
        Assert.Equal("A && B", WindowsTrayIcon.EscapeMenuText("A & B"));
    }

    [Fact]
    public void Truncate_keeps_short_text_and_cuts_long_text()
    {
        var exact = new string('a', 63);
        var longText = string.Concat(Enumerable.Range(0, 100).Select(i => (char)('a' + i % 26)));

        Assert.Equal(exact, WindowsTrayIcon.Truncate(exact, 63));
        var cut = WindowsTrayIcon.Truncate(longText, 63);
        Assert.Equal(63, cut.Length);
        Assert.Equal(longText[..63], cut);
    }

    [Fact]
    public void Truncate_does_not_split_a_surrogate_pair()
    {
        // 62글자 + 이모지(서로게이트 쌍 2글자): 63에서 자르면 앞 반쪽만 남으므로 그것도 뺀다
        var text = new string('a', 62) + "😀" + "b";

        var cut = WindowsTrayIcon.Truncate(text, 63);

        Assert.Equal(new string('a', 62), cut);
        Assert.False(char.IsHighSurrogate(cut[^1]));
        Assert.Equal(new string('a', 62) + "😀", WindowsTrayIcon.Truncate(text, 64));
    }

    [Fact]
    public unsafe void Notification_data_keeps_the_tooltip()
    {
        // NOTIFYICON_VERSION_4에서 NIF_SHOWTIP 없이 NIM_MODIFY하면 기본 툴팁이 꺼진다. 실제 풍선은 띄우지 않는다.
        using var tray = new WindowsTrayIcon(IcoBytes(), "MoniMS");

        var data = tray.NewNotifyData("Title", "Message", warning: true);

        Assert.Equal(TrayNative.NIF_INFO | TrayNative.NIF_SHOWTIP, data.uFlags);
        Assert.Equal(TrayNative.NIIF_WARNING, data.dwInfoFlags);
        Assert.Equal("Title", new string(data.szInfoTitle));
        Assert.Equal("Message", new string(data.szInfo));
        Assert.Equal(TrayNative.NIIF_INFO, tray.NewNotifyData("T", "M", warning: false).dwInfoFlags);
    }

    [Fact]
    public void BuildMenu_maps_ids_to_actions_including_submenus()
    {
        var called = new List<string>();
        var items = new List<TrayMenuItem>
        {
            new("MoniMS", IsEnabled: false, IsBold: true),
            new("Apply preset", Children:
            [
                new("Work & play", () => called.Add("work"), IsChecked: true),
                new("Home", () => called.Add("home")),
            ]),
            TrayMenuItem.Separator,
            new("Exit", () => called.Add("exit")),
        };
        using var tray = new WindowsTrayIcon(IcoBytes(), "MoniMS");

        var actions = tray.BuildMenu(items, out var menu);
        try
        {
            Assert.NotEqual(0, menu);
            Assert.Equal(3, actions.Count);
            Assert.Equal(actions.Count, actions.Keys.Distinct().Count());
            Assert.All(actions.Keys, id => Assert.True(id >= 1));

            foreach (var id in actions.Keys.Order())
                actions[id]();
            Assert.Equal(["work", "home", "exit"], called);
        }
        finally
        {
            TrayNative.DestroyMenu(menu);
        }
    }

    [Fact]
    public void Disabled_items_have_no_action_id()
    {
        var called = false;
        var items = new List<TrayMenuItem>
        {
            new("Applying preset...", () => called = true, IsEnabled: false),
            new("Exit", () => { }),
        };
        using var tray = new WindowsTrayIcon(IcoBytes(), "MoniMS");

        var actions = tray.BuildMenu(items, out var menu);
        try
        {
            Assert.Single(actions);
            foreach (var action in actions.Values)
                action();
            Assert.False(called);
        }
        finally
        {
            TrayNative.DestroyMenu(menu);
        }
    }

    [Fact]
    public void Create_and_dispose_destroys_the_window()
    {
        var tray = new WindowsTrayIcon(IcoBytes(), "MoniMS");
        var hwnd = tray.WindowHandle;

        Assert.True(TrayNative.IsWindow(hwnd));
        tray.Dispose();
        Assert.False(TrayNative.IsWindow(hwnd));
        tray.Dispose(); // 두 번 불러도 괜찮다
    }

    [Fact]
    public void Icon_is_read_from_the_ico_file_and_bad_bytes_give_no_icon()
    {
        var icon = WindowsTrayIcon.CreateIcon(IcoBytes(), 16);
        try
        {
            Assert.NotEqual(0, icon);
        }
        finally
        {
            TrayNative.DestroyIcon(icon);
        }

        Assert.Equal(0, WindowsTrayIcon.CreateIcon([1, 2, 3], 16));
        Assert.Equal(0, WindowsTrayIcon.CreateIcon([0, 0, 1, 0, 5, 0, 16, 16], 16)); // 항목 수만 있고 내용이 잘림
    }

    [Fact]
    public void Notify_icon_data_has_the_native_size()
    {
        // NOTIFYICONDATAW (x64) = 976 바이트. 틀리면 Shell_NotifyIcon이 실패한다.
        Assert.Equal(IntPtr.Size == 8 ? 976 : 956, TrayNative.NotifyIconDataSize);
    }
}
