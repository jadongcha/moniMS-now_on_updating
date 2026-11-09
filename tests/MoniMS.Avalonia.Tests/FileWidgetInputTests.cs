using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

/// <summary>파일 위젯 창의 마우스·키보드·이름 바꾸기. 화면 없는 창에 가짜 셸을 붙이고, 파일과 설정은 임시 폴더에 둔다.</summary>
public sealed class FileWidgetInputTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fwi-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileShell _shell = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly SettingsStore _settings;
    private readonly List<FileWidgetController> _controllers = [];

    public FileWidgetInputTests()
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

    private static void Click(Window window, Control control)
    {
        var point = CenterOf(control, window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, mods);
        Pump(window);
    }

    private static string[] Selected(FileWidgetWindow window) => [.. window.SelectedItems().Select(i => i.Name)];

    /// <summary>첫 줄을 고르고 키보드 초점을 준다.</summary>
    private static void FocusFirst(FileWidgetWindow window)
    {
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        Pump(window);
        Rows(window)[0].Focus();
    }

    private static TextBox RenameBox(FileWidgetWindow window) =>
        Rows(window).SelectMany(r => r.GetVisualDescendants().OfType<TextBox>()).Single(b => b.IsVisible);

    [AvaloniaFact]
    public async Task Double_click_opens_the_item()
    {
        var file = File_("a.txt");
        var window = await Ready(Create());
        var row = Rows(window)[0];

        Click(window, row);
        Assert.Empty(_shell.Calls);
        Click(window, row);

        Assert.Equal([$"Open {file}"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task Double_click_on_a_folder_navigates_even_without_platform_support()
    {
        var sub = Folder("sub");
        var window = await Ready(Create(canAct: false));
        var row = Rows(window)[0];

        Click(window, row);
        Click(window, row);
        await Settle(window);

        Assert.Equal(sub, VmOf(window).CurrentPath);
    }

    [AvaloniaFact]
    public async Task Pressing_empty_space_clears_the_selection()
    {
        File_("a.txt");
        var window = await Ready(Create());
        ListOf(window).SelectedItem = VmOf(window).Items[0];
        Assert.Single(window.SelectedItems());

        var list = ListOf(window);
        var below = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;
        window.MouseDown(below, MouseButton.Left);
        window.MouseUp(below, MouseButton.Left);

        Assert.Empty(window.SelectedItems());
    }

    [AvaloniaFact]
    public async Task Pressing_one_of_many_selected_keeps_them_until_release()
    {
        File_("a.txt");
        File_("b.txt");
        File_("c.txt");
        var window = await Ready(Create());
        var list = ListOf(window);
        list.SelectedItems!.Add(VmOf(window).Items[0]);
        list.SelectedItems.Add(VmOf(window).Items[1]);
        var point = CenterOf(Rows(window)[1], window);

        window.MouseDown(point, MouseButton.Left);
        Assert.Equal(["a.txt", "b.txt"], Selected(window));
        window.MouseUp(point, MouseButton.Left);

        Assert.Equal(["b.txt"], Selected(window));
    }

    [AvaloniaFact]
    public async Task Ctrl_A_selects_all_and_status_counts_them()
    {
        File_("a.txt");
        File_("b.txt");
        File_("c.txt");
        var window = await Ready(Create());
        FocusFirst(window);

        Press(window, PhysicalKey.A, RawInputModifiers.Control);

        Assert.Equal(["a.txt", "b.txt", "c.txt"], Selected(window));
        Assert.Contains(Localizer.Instance.Format("File.Status.SelectedMany", "3"), VmOf(window).StatusText);
    }

    [AvaloniaFact]
    public async Task Typing_jumps_to_a_matching_name()
    {
        File_("alpha.txt");
        File_("beta.txt");
        File_("gamma.txt");
        var window = await Ready(Create());
        FocusFirst(window);

        window.KeyTextInput("g");
        Pump(window);

        Assert.Equal(["gamma.txt"], Selected(window));
    }

    [AvaloniaFact]
    public async Task Shortcuts_call_the_actions()
    {
        var a = File_("a.txt");
        File_("b.txt");
        // 위젯이 보는 폴더 밖의 파일
        Directory.CreateDirectory(Path.Combine(_dir, "ext"));
        var other = Path.Combine(_dir, "ext", "o.txt");
        File.WriteAllText(other, "x");
        var window = await Ready(Create());
        var vm = VmOf(window);
        FocusFirst(window);

        Press(window, PhysicalKey.Enter);
        Assert.Equal([$"Open {a}"], _shell.Calls);

        Press(window, PhysicalKey.Delete);
        Press(window, PhysicalKey.Delete, RawInputModifiers.Shift);
        Press(window, PhysicalKey.C, RawInputModifiers.Control);
        Press(window, PhysicalKey.X, RawInputModifiers.Control);
        Press(window, PhysicalKey.C, RawInputModifiers.Control | RawInputModifiers.Shift);
        Press(window, PhysicalKey.Enter, RawInputModifiers.Alt);
        Assert.Equal(
        [
            $"Open {a}", $"Delete {a}", $"Delete permanently {a}", $"SetClipboard copy {a}", $"SetClipboard cut {a}", $"CopyPaths {a}",
            $"Properties {a}",
        ], _shell.Calls);

        _shell.ClipboardPaths = [other];
        _shell.ClipboardCut = false;
        Press(window, PhysicalKey.V, RawInputModifiers.Control);
        await WaitFor(() => _shell.Calls.Contains($"Transfer Copy {other} -> {vm.CurrentPath}"), "the paste");

        // Ctrl+Shift+N: 새 폴더를 만들고 이름 바꾸기를 시작한다
        Press(window, PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        await WaitFor(() => vm.Items.Any(i => i.IsRenaming), "the new folder rename");
        Assert.Equal(Localizer.Instance["File.NewFolder"], vm.Items.Single(i => i.IsRenaming).Name);
        Press(window, PhysicalKey.Escape);
        Assert.DoesNotContain(vm.Items, i => i.IsRenaming);

        // F5, Ctrl+R: 다시 읽는다
        var late = File_("late.txt");
        Press(window, PhysicalKey.F5);
        await Settle(window);
        Assert.Contains(vm.Items, i => i.Path == late);
        File.Delete(late);
        Press(window, PhysicalKey.R, RawInputModifiers.Control);
        await Settle(window);
        Assert.DoesNotContain(vm.Items, i => i.Path == late);
    }

    [AvaloniaFact]
    public async Task Backspace_goes_back_and_enter_on_a_folder_opens_it()
    {
        var sub = Folder("sub");
        var window = await Ready(Create());
        var vm = VmOf(window);
        FocusFirst(window);

        Press(window, PhysicalKey.Enter);
        await Settle(window);
        Assert.Equal(sub, vm.CurrentPath);

        Press(window, PhysicalKey.Backspace);
        await Settle(window);
        Assert.Equal(Root, vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task F2_renames_only_a_single_selection()
    {
        File_("a.txt");
        File_("b.txt");
        var window = await Ready(Create());
        var vm = VmOf(window);
        var list = ListOf(window);
        list.SelectedItems!.Add(vm.Items[0]);
        list.SelectedItems.Add(vm.Items[1]);
        Rows(window)[0].Focus();

        Press(window, PhysicalKey.F2);
        Assert.DoesNotContain(vm.Items, i => i.IsRenaming);

        list.SelectedItem = vm.Items[1];
        Rows(window)[1].Focus();
        Press(window, PhysicalKey.F2);
        Assert.True(vm.Items[1].IsRenaming);
    }

    [AvaloniaFact]
    public async Task Alt_arrows_navigate_even_with_focus_in_the_list()
    {
        var sub = Folder("sub");
        var window = await Ready(Create());
        var vm = VmOf(window);
        FocusFirst(window);
        vm.Navigate(sub);
        await Settle(window);
        Rows(window).FirstOrDefault()?.Focus();
        ListOf(window).Focus();

        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        await Settle(window);
        Assert.Equal(Root, vm.CurrentPath);

        Press(window, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        await Settle(window);
        Assert.Equal(sub, vm.CurrentPath);

        Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        await Settle(window);
        Assert.Equal(Root, vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task Mouse_back_and_forward_buttons_navigate()
    {
        var sub = Folder("sub");
        var window = await Ready(Create());
        var vm = VmOf(window);
        vm.Navigate(sub);
        await Settle(window);
        var point = new Point(window.Width / 2, window.Height / 2);

        window.MouseDown(point, MouseButton.XButton1);
        window.MouseUp(point, MouseButton.XButton1);
        await Settle(window);
        Assert.Equal(Root, vm.CurrentPath);

        window.MouseDown(point, MouseButton.XButton2);
        window.MouseUp(point, MouseButton.XButton2);
        await Settle(window);
        Assert.Equal(sub, vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task Rename_box_selects_the_name_without_the_extension()
    {
        File_("report.final.txt");
        var window = await Ready(Create());
        FocusFirst(window);

        Press(window, PhysicalKey.F2);

        var box = RenameBox(window);
        Assert.Equal("report.final.txt", box.Text);
        Assert.Equal(0, Math.Min(box.SelectionStart, box.SelectionEnd));
        Assert.Equal("report.final".Length, Math.Max(box.SelectionStart, box.SelectionEnd));
        Assert.True(box.IsFocused);
    }

    [AvaloniaFact]
    public async Task Enter_commits_the_rename()
    {
        var a = File_("a.txt");
        var window = await Ready(Create());
        FocusFirst(window);
        Press(window, PhysicalKey.F2);

        RenameBox(window).Text = "b.txt";
        Press(window, PhysicalKey.Enter);
        await WaitFor(() => _shell.Calls.Contains($"Rename {a} -> b.txt"), "the rename");

        Assert.DoesNotContain(VmOf(window).Items, i => i.IsRenaming);
    }

    [AvaloniaFact]
    public async Task Escape_cancels_rename()
    {
        File_("a.txt");
        var window = await Ready(Create());
        FocusFirst(window);
        Press(window, PhysicalKey.F2);
        RenameBox(window).Text = "b.txt";

        Press(window, PhysicalKey.Escape);
        await Settle(window);

        Assert.DoesNotContain(VmOf(window).Items, i => i.IsRenaming);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Rename_is_not_committed_twice_while_the_prompt_is_open()
    {
        var a = File_("a.txt");
        File_("b.txt");
        var window = await Ready(Create());
        FocusFirst(window);
        Press(window, PhysicalKey.F2);
        RenameBox(window).Text = "a.md"; // 확장자를 바꾸면 묻는다
        var gate = new TaskCompletionSource<bool>();
        _dialogs.ConfirmGate = gate;

        Press(window, PhysicalKey.Enter);
        Assert.Single(_dialogs.Messages);

        // 확인을 기다리는 동안 초점을 잃거나 창이 비활성화돼도 다시 묻지 않는다
        Rows(window)[1].Focus();
        Pump(window);
        window.CommitRenameOnDeactivated();
        Pump(window);
        Assert.Single(_dialogs.Messages);
        Assert.Empty(_shell.Calls);

        gate.SetResult(true);
        await WaitFor(() => _shell.Calls.Count > 0, "the rename");
        Assert.Equal([$"Rename {a} -> a.md"], _shell.Calls);
        Assert.Single(_dialogs.Messages);
    }

    [AvaloniaFact]
    public async Task Losing_focus_commits_a_valid_rename_and_cancels_an_invalid_one()
    {
        var a = File_("a.txt");
        File_("b.txt");
        var window = await Ready(Create());
        var vm = VmOf(window);
        FocusFirst(window);
        Press(window, PhysicalKey.F2);
        RenameBox(window).Text = "x/y";

        window.CommitRenameOnDeactivated();
        await Settle(window);
        Assert.DoesNotContain(vm.Items, i => i.IsRenaming); // 잘못된 이름은 취소
        Assert.Empty(_shell.Calls);

        FocusFirst(window);
        Press(window, PhysicalKey.F2);
        RenameBox(window).Text = "c.txt";
        window.CommitRenameOnDeactivated();
        await WaitFor(() => _shell.Calls.Count > 0, "the rename");
        Assert.Equal([$"Rename {a} -> c.txt"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task Shortcuts_are_ignored_while_renaming_and_in_edit_mode()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        FocusFirst(window);
        Press(window, PhysicalKey.F2);

        Press(window, PhysicalKey.Delete);
        Press(window, PhysicalKey.A, RawInputModifiers.Control);
        Press(window, PhysicalKey.N, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.Empty(_shell.Calls);
        Assert.Single(Directory.GetDirectories(Root).Concat(Directory.GetFiles(Root)));
        Press(window, PhysicalKey.Escape);

        c.SetEditMode(true);
        Pump(window);
        FocusFirst(window);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Delete);
        Press(window, PhysicalKey.C, RawInputModifiers.Control);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Rename_delete_and_copy_shortcuts_are_ignored_without_platform_support()
    {
        File_("a.txt");
        var window = await Ready(Create(canAct: false));
        FocusFirst(window);

        Press(window, PhysicalKey.F2);
        Press(window, PhysicalKey.Delete);
        Press(window, PhysicalKey.C, RawInputModifiers.Control);
        Press(window, PhysicalKey.Enter);

        Assert.DoesNotContain(VmOf(window).Items, i => i.IsRenaming);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Add_folder_goes_through_the_actions()
    {
        var picked = Folder("picked");
        var c = Create();
        var window = await Ready(c);
        _dialogs.Folders = [picked];
        var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("fw-flat") && b.Command is null && b.Content is StackPanel);

        Click(window, button);
        await WaitFor(() => c.ContainsFolder(picked), "the added folder");

        Assert.Contains(picked, c.Layout.Folders);
    }
}
