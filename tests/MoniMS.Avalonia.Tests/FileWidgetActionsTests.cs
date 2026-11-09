using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

/// <summary>파일 동작을 창 없이 시험한다. 파일 시스템은 임시 폴더, OS 동작은 가짜 셸이다.</summary>
public sealed class FileWidgetActionsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fwa-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileShell _shell = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeSidebar _sidebar = new();
    private readonly List<FileWidgetViewModel> _created = [];

    public FileWidgetActionsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var vm in _created)
            vm.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class FakeSidebar : IFileSidebar
    {
        public List<string> Added { get; } = [];

        public void AddFolders(IEnumerable<string> folders) => Added.AddRange(folders);

        public void RemoveFolder(string folder)
        {
        }

        public bool ContainsFolder(string folder) => false;
    }

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([_dir, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private string File_(string name, params string[] folder)
    {
        var path = Path.Combine(Folder(folder), name);
        File.WriteAllText(path, "x");
        return path;
    }

    /// <summary>임시 폴더를 연 보기 모델과 동작 (항목은 vm.Items에 들어 있다).</summary>
    private async Task<(FileWidgetViewModel Vm, FileWidgetActions Actions)> Create(bool canAct = true)
    {
        var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), _shell, NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance);
        _created.Add(vm);
        vm.SetFolders([_dir], null);
        await vm.PendingLoad!;
        return (vm, new FileWidgetActions(vm, _shell, _dialogs, _sidebar, new FakeCapabilities(canAct), () => 0));
    }

    private static FileItemViewModel Item(FileWidgetViewModel vm, string name) => vm.Items.First(i => i.Name == name);

    [AvaloniaFact]
    public async Task Single_folder_opens_inside_the_widget()
    {
        var sub = Folder("sub");
        var (vm, actions) = await Create();

        await actions.OpenAsync([Item(vm, "sub")]);

        Assert.Equal(sub, vm.CurrentPath);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task More_than_15_items_ask_first()
    {
        for (var i = 0; i < 16; i++)
            File_($"f{i:00}.txt");
        var (vm, actions) = await Create();

        _dialogs.Confirm = false;
        await actions.OpenAsync([.. vm.Items]);
        Assert.Single(_dialogs.Messages);
        Assert.Contains("16", _dialogs.Messages[0]);
        Assert.Empty(_shell.Calls);

        _dialogs.Confirm = true;
        await actions.OpenAsync([.. vm.Items]);
        Assert.Equal(16, _shell.Calls.Count(c => c.StartsWith("Open ", StringComparison.Ordinal)));

        // 15개까지는 묻지 않는다
        _dialogs.Messages.Clear();
        _shell.Calls.Clear();
        await actions.OpenAsync([.. vm.Items.Take(FileWidgetActions.ConfirmOpenCount)]);
        Assert.Empty(_dialogs.Messages);
        Assert.Equal(15, _shell.Calls.Count);
    }

    [AvaloniaFact]
    public async Task Mixed_selection_opens_folders_in_the_file_manager()
    {
        var sub = Folder("sub");
        var file = File_("a.txt");
        var (vm, actions) = await Create();

        await actions.OpenAsync([Item(vm, "sub"), Item(vm, "a.txt")]);

        Assert.Equal([$"OpenFolder {sub}", $"Open {file}"], _shell.Calls);
        Assert.Equal(_dir, vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task Paste_of_a_cut_clears_the_clipboard_after_success()
    {
        var source = File_("a.txt", "from");
        var target = Folder("to");
        var (_, actions) = await Create();
        _shell.ClipboardPaths = [source];
        _shell.ClipboardCut = true;

        await actions.PasteAsync(target);

        Assert.Contains($"Transfer Move {source} -> {target}", _shell.Calls);
        Assert.Empty(_shell.ClipboardPaths);

        // 실패하면 지우지 않는다
        _shell.ClipboardPaths = [source];
        _shell.Result = false;
        await actions.PasteAsync(target);
        Assert.Equal([source], _shell.ClipboardPaths);
    }

    [AvaloniaFact]
    public async Task Pasting_a_folder_into_itself_explains_why()
    {
        var outer = Folder("outer");
        var inner = Folder("outer", "inner");
        var (vm, actions) = await Create();
        _shell.ClipboardPaths = [outer];

        await actions.PasteAsync(inner);

        Assert.Equal(Localizer.Instance["File.Error.IntoItself"], vm.Error);
        Assert.DoesNotContain(_shell.Calls, c => c.StartsWith("Transfer", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Busy_clipboard_shows_an_error()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        _shell.Throw = new IOException("busy");

        actions.Copy([Item(vm, "a.txt")], cut: false);

        Assert.Equal(Localizer.Instance.Format("File.Error.Clipboard", "busy"), vm.Error);
    }

    [AvaloniaFact]
    public async Task User_cancel_is_silent()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        _shell.Throw = new OperationCanceledException();

        await actions.OpenAsync([Item(vm, "a.txt")]);
        await actions.DeleteAsync([Item(vm, "a.txt")], permanently: false);

        Assert.Equal(2, _shell.Calls.Count);
        Assert.Null(vm.Error);
    }

    [AvaloniaFact]
    public async Task Failures_go_to_the_status_bar_instead_of_throwing()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        _shell.Throw = new UnauthorizedAccessException("nope");

        await actions.OpenAsync([Item(vm, "a.txt")]);

        Assert.Equal("nope", vm.Error);
    }

    [AvaloniaFact]
    public async Task New_folder_is_unique_and_starts_rename()
    {
        var existing = Folder(Localizer.Instance["File.NewFolder"]);
        var (vm, actions) = await Create();
        ItemsLoadedEventArgs? loaded = null;
        vm.ItemsLoaded += (_, e) => loaded = e;

        await actions.NewFolderAsync();

        var created = Directory.GetDirectories(_dir).Single(d => d != existing);
        Assert.NotNull(loaded);
        Assert.True(loaded.Rename);
        Assert.Equal([created], loaded.Select);
        Assert.Contains(vm.Items, i => i.Path == created);
    }

    [AvaloniaFact]
    public async Task Empty_folder_accepts_paste_and_new_folder()
    {
        var source = File_("a.txt", "from");
        var empty = Folder("empty");
        var (vm, actions) = await Create();
        vm.Navigate(empty);
        await vm.PendingLoad!;
        Assert.Equal(Localizer.Instance["File.Message.Empty"], vm.Message);
        _shell.ClipboardPaths = [source];

        await actions.PasteAsync(vm.CurrentPath);
        await actions.NewFolderAsync();

        Assert.Equal([$"Transfer Copy {source} -> {empty}"], _shell.Calls);
        Assert.Single(Directory.GetDirectories(empty));
    }

    [AvaloniaFact]
    public async Task Empty_folder_is_recognised_in_any_language()
    {
        var empty = Folder("empty");
        var (vm, actions) = await Create();
        vm.Navigate(empty);
        await vm.PendingLoad!;
        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);

            await actions.NewFolderAsync();

            Assert.Single(Directory.GetDirectories(empty));
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public async Task Unreadable_folder_refuses_paste_and_new_folder()
    {
        var source = File_("a.txt", "from");
        var gone = Path.Combine(_dir, "gone");
        var (vm, actions) = await Create();
        vm.Navigate(gone);
        await vm.PendingLoad!;
        Assert.NotNull(vm.Message);
        _shell.ClipboardPaths = [source];

        await actions.PasteAsync(vm.CurrentPath);
        await actions.NewFolderAsync();

        Assert.Empty(_shell.Calls);
        Assert.False(Directory.Exists(gone));
    }

    [AvaloniaFact]
    public async Task Same_name_ends_rename_without_touching_the_file()
    {
        File_("a.txt");
        var (vm, actions) = await Create();

        var outcome = await actions.CommitRenameAsync(Item(vm, "a.txt"), "a.txt", fromEnter: true);

        Assert.Equal(RenameOutcome.Finished, outcome);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Rename_calls_the_shell_and_closes_the_box()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        var item = Item(vm, "a.txt");
        item.IsRenaming = true;

        var outcome = await actions.CommitRenameAsync(item, "  b.txt ", fromEnter: true);

        Assert.Equal(RenameOutcome.Finished, outcome);
        Assert.Equal([$"Rename {item.Path} -> b.txt"], _shell.Calls);
        Assert.False(item.IsRenaming);
    }

    [AvaloniaFact]
    public async Task Invalid_name_keeps_editing_on_enter_and_cancels_on_focus_loss()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        var item = Item(vm, "a.txt");

        Assert.Equal(RenameOutcome.KeepEditing, await actions.CommitRenameAsync(item, "a/b", fromEnter: true));
        Assert.NotNull(vm.Error);
        Assert.Equal(RenameOutcome.Finished, await actions.CommitRenameAsync(item, "a/b", fromEnter: false));
        Assert.Equal(RenameOutcome.KeepEditing, await actions.CommitRenameAsync(item, "  ", fromEnter: true));
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task Changing_the_extension_asks_first()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        var item = Item(vm, "a.txt");
        var question = Localizer.Instance["File.Confirm.Extension"];

        _dialogs.Confirm = false;
        Assert.Equal(RenameOutcome.KeepEditing, await actions.CommitRenameAsync(item, "a.md", fromEnter: true));
        Assert.Equal(RenameOutcome.Finished, await actions.CommitRenameAsync(item, "a.md", fromEnter: false));
        Assert.Equal([question, question], _dialogs.Messages);
        Assert.Empty(_shell.Calls);

        _dialogs.Confirm = true;
        Assert.Equal(RenameOutcome.Finished, await actions.CommitRenameAsync(item, "a.md", fromEnter: true));
        Assert.Equal([$"Rename {item.Path} -> a.md"], _shell.Calls);
    }

    [AvaloniaFact]
    public async Task A_prompt_that_cannot_open_is_reported_instead_of_thrown()
    {
        for (var i = 0; i < 16; i++)
            File_($"f{i:00}.txt");
        var (vm, actions) = await Create();
        _dialogs.ConfirmThrows = new InvalidOperationException("Cannot show window with non-visible owner.");

        // 이름 바꾸기: 계속 고치게 하고 상태 표시줄에 알린다
        var item = Item(vm, "f00.txt");
        var outcome = await actions.CommitRenameAsync(item, "f00.md", fromEnter: true);
        Assert.Equal(RenameOutcome.KeepEditing, outcome);
        Assert.Equal("Cannot show window with non-visible owner.", vm.Error);
        Assert.Empty(_shell.Calls);

        // 여러 개 열기: 아무것도 열지 않는다
        vm.ShowError("x");
        await actions.OpenAsync([.. vm.Items]);
        Assert.Equal("Cannot show window with non-visible owner.", vm.Error);
        Assert.Empty(_shell.Calls);
    }

    [AvaloniaFact]
    public async Task A_failed_rename_shows_the_message_and_keeps_editing_on_enter()
    {
        File_("a.txt");
        var (vm, actions) = await Create();
        _shell.Throw = new IOException("in use");

        var outcome = await actions.CommitRenameAsync(Item(vm, "a.txt"), "b.txt", fromEnter: true);

        Assert.Equal(RenameOutcome.KeepEditing, outcome);
        Assert.Equal("in use", vm.Error);
    }

    [AvaloniaFact]
    public async Task Adding_folders_goes_through_the_sidebar_even_without_platform_support()
    {
        var picked = Folder("picked");
        var (_, actions) = await Create(canAct: false);
        _dialogs.Folders = [picked];

        await actions.AddFoldersAsync();

        Assert.Equal([picked], _sidebar.Added);
    }

    [AvaloniaFact]
    public async Task Actions_do_nothing_without_platform_support()
    {
        var sub = Folder("sub");
        var file = File_("a.txt");
        var (vm, actions) = await Create(canAct: false);
        _shell.ClipboardPaths = [file];
        var item = Item(vm, "a.txt");

        await actions.OpenAsync([item]);
        await actions.OpenWithAsync(item);
        await actions.OpenFolderAsync(_dir);
        await actions.RevealAsync(file);
        actions.Copy([item], cut: true);
        actions.CopyAsPath([file]);
        await actions.PasteAsync(sub);
        await actions.DeleteAsync([item], permanently: true);
        await actions.NewFolderAsync();
        await actions.TransferAsync([file], sub, TransferAction.Copy);
        actions.ShowProperties([file]);
        Assert.False(actions.ClipboardHasFiles());
        Assert.Equal(RenameOutcome.Finished, await actions.CommitRenameAsync(item, "b.txt", fromEnter: true));

        Assert.Empty(_shell.Calls);
        Assert.Single(Directory.GetDirectories(_dir)); // 새 폴더도 만들지 않았다

        // 폴더 이동은 된다
        await actions.OpenAsync([Item(vm, "sub")]);
        Assert.Equal(sub, vm.CurrentPath);
    }
}
