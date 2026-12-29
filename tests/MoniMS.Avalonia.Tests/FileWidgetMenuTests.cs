using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>파일 위젯 창의 우클릭 메뉴. 화면 없는 창에 가짜 셸을 붙이고, 파일과 설정은 임시 폴더에 둔다.</summary>
public sealed class FileWidgetMenuTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fwm-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileShell _shell = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly SettingsStore _settings;
    private readonly List<FileWidgetController> _controllers = [];

    public FileWidgetMenuTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
    }

    public void Dispose()
    {
        foreach (var c in _controllers)
            c.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Root => Path.Combine(_dir, "files");

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([Root, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private string File_(string name, params string[] folder)
    {
        var path = Path.Combine(Folder(folder), name);
        File.WriteAllText(path, "x");
        return path;
    }

    private FileWidgetController Create(bool canAct = true)
    {
        var l = _settings.Current.FileWidget;
        l.Visible = true;
        l.Folders = [Folder()];
        l.Left = 100;
        l.Top = 50;
        var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), _shell, NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance);
        var c = new FileWidgetController(_settings, new FakeTheme(), vm, _shell, _dialogs, new FakeCapabilities(canAct),
            new FakeWidgetPlatform(), NullLogger<FileWidgetController>.Instance)
        {
            ScreensOverride = () => [new ScreenArea(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1040), 1, true)],
            RecreateDelay = TimeSpan.FromMilliseconds(1),
        };
        _controllers.Add(c);
        return c;
    }

    private static FileWidgetViewModel VmOf(FileWidgetWindow window) => (FileWidgetViewModel)window.DataContext!;

    private static async Task<FileWidgetWindow> Ready(FileWidgetController c)
    {
        c.Initialize();
        var window = c.CurrentWindow!;
        await Settle(window);
        return window;
    }

    private static async Task Settle(FileWidgetWindow window)
    {
        if (VmOf(window).PendingLoad is { } load)
            await load;
        Pump(window);
    }

    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
        Assert.True(condition(), "timed out waiting for " + what);
    }

    private static ListBox ListOf(Window window) => window.FindControl<ListBox>("FileList")!;

    private static List<ListBoxItem> Rows(Window window) => [.. ListOf(window).GetVisualDescendants().OfType<ListBoxItem>()];

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void RightClick(Window window, Point point, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.MouseDown(point, MouseButton.Right, mods);
        window.MouseUp(point, MouseButton.Right, mods);
        Pump(window);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, mods);
        Pump(window);
    }

    private static void Raise(Control source, Key key, KeyModifiers mods = KeyModifiers.None) =>
        source.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Source = source, Key = key, KeyModifiers = mods });

    /// <summary>메뉴 키는 뗄 때 메뉴가 열린다.</summary>
    private static void PressMenuKey(Window window)
    {
        window.KeyPressQwerty(PhysicalKey.ContextMenu, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.ContextMenu, RawInputModifiers.None);
        Pump(window);
    }

    private static string[] Headers(ContextMenu menu) =>
        [.. menu.Items.Select(i => i is MenuItem m ? m.Header?.ToString() ?? "" : "-")];

    private static string L(string key) => Localizer.Instance["File.Menu." + key];

    [AvaloniaFact]
    public async Task Right_click_selects_the_item_and_opens_the_menu()
    {
        File_("a.txt");
        File_("b.txt");
        var window = await Ready(Create());
        var rows = Rows(window);

        RightClick(window, CenterOf(rows[1], window));

        Assert.Equal(["b.txt"], window.SelectedItems().Select(i => i.Name));
        var menu = window.CurrentMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        Assert.Equal(L("Open"), Headers(menu)[0]);
        Assert.Contains(L("Rename"), Headers(menu));
    }

    [AvaloniaFact]
    public async Task Right_click_on_a_selected_item_keeps_the_selection()
    {
        File_("a.txt");
        File_("b.txt");
        File_("c.txt");
        var window = await Ready(Create());
        var vm = VmOf(window);
        var selected = ListOf(window).SelectedItems!;
        selected.Add(vm.Items[0]);
        selected.Add(vm.Items[1]);

        RightClick(window, CenterOf(Rows(window)[1], window));

        Assert.Equal(["a.txt", "b.txt"], window.SelectedItems().Select(i => i.Name));
        Assert.NotNull(window.CurrentMenu);
        Assert.False(Assert.IsType<MenuItem>(window.CurrentMenu.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == L("Rename"))).IsEnabled);
    }

    [AvaloniaFact]
    public async Task Right_click_on_empty_space_opens_the_folder_menu_and_clears_the_selection()
    {
        File_("a.txt");
        var window = await Ready(Create());
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        var list = ListOf(window);
        var below = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;

        RightClick(window, below);

        Assert.Empty(window.SelectedItems());
        Assert.NotNull(window.CurrentMenu);
        Assert.Contains(L("SortBy"), Headers(window.CurrentMenu));
        Assert.Contains(L("NewFolder"), Headers(window.CurrentMenu));
    }

    [AvaloniaFact]
    public async Task Menu_follows_the_widget_look()
    {
        File_("a.txt");
        var window = await Ready(Create());

        RightClick(window, CenterOf(Rows(window)[0], window));

        var menu = window.CurrentMenu!;
        var border = menu.GetVisualDescendants().OfType<Border>().First();
        Assert.Equal(220, border.MinWidth);
        Assert.IsAssignableFrom<ISolidColorBrush>(border.Background);
        var expected = ((ISolidColorBrush)window.FindResource("FwMenuBackground")!).Color;
        Assert.Equal(expected, ((ISolidColorBrush)border.Background!).Color);
        var item = menu.GetVisualDescendants().OfType<MenuItem>().First();
        Assert.Equal(30, item.Bounds.Height);
    }

    [AvaloniaFact]
    public async Task Shift_right_click_opens_the_os_menu_at_the_pointer()
    {
        var a = File_("a.txt");
        var window = await Ready(Create());
        var point = CenterOf(Rows(window)[0], window);
        var screen = window.PointToScreen(point);

        RightClick(window, point, RawInputModifiers.Shift);
        await WaitFor(() => _shell.Calls.Count > 0, "the os menu");

        Assert.Null(window.CurrentMenu);
        Assert.Equal([$"ItemsMenu {a} at {screen.X},{screen.Y} extended"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task Shift_right_click_on_empty_space_opens_the_os_folder_menu()
    {
        File_("a.txt");
        var window = await Ready(Create());
        var list = ListOf(window);
        var point = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;
        var screen = window.PointToScreen(point);

        RightClick(window, point, RawInputModifiers.Shift);
        await WaitFor(() => _shell.Calls.Count > 0, "the os menu");

        Assert.Equal([$"FolderMenu {Root} at {screen.X},{screen.Y} extended"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task Background_menu_entries_are_enabled_in_an_empty_folder()
    {
        _shell.ClipboardPaths = [Path.Combine(_dir, "copied.txt")];
        Folder();
        var window = await Ready(Create());
        Assert.Equal(Localizer.Instance["File.Message.Empty"], VmOf(window).Message);
        var list = ListOf(window);
        var below = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;

        RightClick(window, below);

        var items = window.CurrentMenu!.Items.OfType<MenuItem>().ToList();
        foreach (var key in new[] { "Paste", "NewFolder", "OpenInExplorer", "Properties", "ShowMore" })
            Assert.True(items.Single(m => m.Header?.ToString() == L(key)).IsEnabled, key);
    }

    [AvaloniaFact]
    public async Task Shift_right_click_in_an_empty_folder_opens_the_os_folder_menu()
    {
        Folder();
        var window = await Ready(Create());
        var list = ListOf(window);
        var point = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;
        var screen = window.PointToScreen(point);

        RightClick(window, point, RawInputModifiers.Shift);
        await WaitFor(() => _shell.Calls.Count > 0, "the os menu");

        Assert.Equal([$"FolderMenu {Root} at {screen.X},{screen.Y} extended"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task Background_menu_entries_stay_disabled_in_an_unreadable_folder()
    {
        _shell.ClipboardPaths = [Path.Combine(_dir, "copied.txt")];
        var c = Create();
        c.Layout.Folders = [Path.Combine(_dir, "gone")];
        var window = await Ready(c);
        Assert.NotNull(VmOf(window).Message);
        var list = ListOf(window);
        var below = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;

        RightClick(window, below);

        var items = window.CurrentMenu!.Items.OfType<MenuItem>().ToList();
        foreach (var key in new[] { "Paste", "NewFolder", "OpenInExplorer", "Properties", "ShowMore" })
            Assert.False(items.Single(m => m.Header?.ToString() == L(key)).IsEnabled, key);
    }

    [AvaloniaFact]
    public async Task Show_more_options_opens_the_os_menu_after_the_menu_closes()
    {
        var a = File_("a.txt");
        var window = await Ready(Create());
        RightClick(window, CenterOf(Rows(window)[0], window));
        var more = window.CurrentMenu!.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == L("ShowMore"));

        more.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await WaitFor(() => _shell.Calls.Count > 0, "the os menu");

        Assert.StartsWith($"ItemsMenu {a} at ", _shell.Calls[0]);
        Assert.DoesNotContain("extended", _shell.Calls[0]);
    }

    [AvaloniaFact]
    public async Task Show_more_options_reads_shift_pressed_inside_the_menu()
    {
        var a = File_("a.txt");
        var window = await Ready(Create());

        // Shift 없이 연 뒤, 열린 메뉴 안에서 Shift를 누르고 "Show more options"
        RightClick(window, CenterOf(Rows(window)[0], window));
        var more = window.CurrentMenu!.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == L("ShowMore"));
        // 전제: 키보드 초점은 열린 메뉴 안에 있다 (키가 메뉴로 간다). 메뉴의 팝업은 창의 이벤트 경로에 들지 않는다.
        Assert.True(window.CurrentMenu.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        more.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await WaitFor(() => _shell.Calls.Count > 0, "the extended os menu");

        Assert.StartsWith($"ItemsMenu {a} at ", _shell.Calls[0]);
        Assert.EndsWith(" extended", _shell.Calls[0]);

        // 다시 열고, 메뉴 안에서 Shift를 눌렀다 뗀 뒤라면 확장 메뉴가 아니다
        RightClick(window, CenterOf(Rows(window)[0], window));
        more = window.CurrentMenu!.Items.OfType<MenuItem>().Single(m => m.Header?.ToString() == L("ShowMore"));
        Assert.True(window.CurrentMenu.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.ShiftLeft, RawInputModifiers.None);
        more.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await WaitFor(() => _shell.Calls.Count > 1, "the plain os menu");

        Assert.StartsWith($"ItemsMenu {a} at ", _shell.Calls[1]);
        Assert.DoesNotContain("extended", _shell.Calls[1]);
    }

    [AvaloniaFact]
    public async Task Os_rename_verb_starts_the_inline_rename()
    {
        File_("a.txt");
        _shell.MenuVerb = "rename";
        var window = await Ready(Create());

        RightClick(window, CenterOf(Rows(window)[0], window), RawInputModifiers.Shift);
        await WaitFor(() => VmOf(window).Items.Any(i => i.IsRenaming), "the rename");

        Assert.True(_shell.VerbHandled);
    }

    [AvaloniaFact]
    public async Task Edit_mode_shows_no_menu()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        Pump(window);
        Rows(window)[0].Focus();
        c.SetEditMode(true);
        Pump(window);

        PressMenuKey(window);

        Assert.Null(window.CurrentMenu);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Rename_box_keeps_its_own_menu()
    {
        File_("a.txt");
        var window = await Ready(Create());
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        Pump(window);
        Rows(window)[0].Focus();
        Press(window, PhysicalKey.F2);
        var box = Rows(window).SelectMany(r => r.GetVisualDescendants().OfType<TextBox>()).Single(b => b.IsVisible);

        RightClick(window, CenterOf(box, window));

        Assert.Null(window.CurrentMenu);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Keyboard_menu_key_opens_the_menu_for_the_focused_row()
    {
        File_("a.txt");
        var window = await Ready(Create());
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        Pump(window);
        Rows(window)[0].Focus();

        PressMenuKey(window);

        Assert.NotNull(window.CurrentMenu);
        Assert.Equal(L("Open"), Headers(window.CurrentMenu)[0]);
    }

    [AvaloniaFact]
    public async Task Shortcuts_are_ignored_while_a_menu_is_open()
    {
        var sub = Folder("sub");
        File_("a.txt", "sub");
        var other = Path.Combine(_dir, "ext.txt");
        File.WriteAllText(other, "x");
        var window = await Ready(Create());
        var vm = VmOf(window);
        vm.Navigate(sub);
        await Settle(window);
        _shell.ClipboardPaths = [other];

        RightClick(window, CenterOf(Rows(window)[0], window));
        Assert.True(window.CurrentMenu!.IsOpen);
        var late = File_("late.txt", "sub");

        // 메뉴가 열린 동안 키가 창까지 올라오는 경우를 직접 흉내 낸다 (초점이 목록에 남아 있거나 팝업이 창 안에 그려질 때)
        var list = ListOf(window);
        Raise(list, Key.F5);
        await Settle(window);
        Raise(list, Key.Back);
        await Settle(window);
        Raise(list, Key.V, KeyModifiers.Control);
        await Settle(window);
        Press(window, PhysicalKey.F5);
        Press(window, PhysicalKey.V, RawInputModifiers.Control);
        await Settle(window);

        Assert.True(window.CurrentMenu.IsOpen);
        Assert.Equal(sub, vm.CurrentPath);
        Assert.DoesNotContain(vm.Items, i => i.Path == late);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Sidebar_right_click_opens_the_sidebar_menu()
    {
        File_("a.txt");
        var window = await Ready(Create());
        var row = window.FindControl<ListBox>("SidebarList")!.GetVisualDescendants().OfType<ListBoxItem>().First();

        RightClick(window, CenterOf(row, window));

        var menu = window.CurrentMenu;
        Assert.NotNull(menu);
        Assert.Equal(L("Open"), Headers(menu)[0]);
        Assert.Contains(L("RemoveFromSidebar"), Headers(menu));
        Assert.Contains(L("AddFolder"), Headers(menu));
    }
}
