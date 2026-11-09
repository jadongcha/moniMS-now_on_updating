using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

public sealed class FileWidgetViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-filevm-" + Guid.NewGuid().ToString("N"));
    private readonly List<FileWidgetViewModel> _created = [];

    public FileWidgetViewModelTests() => Directory.CreateDirectory(_dir);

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

    private FileWidgetViewModel Create() =>
        Track(new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), new FakeFileShell(), NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance));

    private FileWidgetViewModel Track(FileWidgetViewModel vm)
    {
        _created.Add(vm);
        return vm;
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

    private static async Task Loaded(FileWidgetViewModel vm)
    {
        if (vm.PendingLoad is { } load)
            await load;
    }

    private static string[] Names(FileWidgetViewModel vm) => [.. vm.Items.Select(i => i.Name)];

    [AvaloniaFact]
    public async Task Folder_contents_are_sorted_folders_first()
    {
        File_("b.txt");
        File_("a.txt");
        Folder("zdir");
        Folder("adir");
        var vm = Create();

        vm.SetFolders([_dir], null);
        await Loaded(vm);

        Assert.Equal(["adir", "zdir", "a.txt", "b.txt"], Names(vm));
        Assert.Null(vm.Message);
    }

    [AvaloniaFact]
    public async Task Reload_keeps_rows_and_adds_only_new_ones()
    {
        File_("a.txt");
        File_("c.txt");
        var vm = Create();
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        var a = vm.Items[0];
        var c = vm.Items[1];

        File_("b.txt");
        vm.RefreshCommand.Execute(null);
        await Loaded(vm);

        Assert.Equal(["a.txt", "b.txt", "c.txt"], Names(vm));
        Assert.Same(a, vm.Items[0]);
        Assert.Same(c, vm.Items[2]);
    }

    [AvaloniaFact]
    public async Task Missing_folder_shows_a_message_and_clears_the_list()
    {
        File_("a.txt");
        var vm = Create();
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        Assert.Single(vm.Items);

        vm.Navigate(Path.Combine(_dir, "nope"));
        await Loaded(vm);

        Assert.Empty(vm.Items);
        Assert.StartsWith("This folder can't be found.", vm.Message);
    }

    [AvaloniaFact]
    public async Task Late_load_of_an_old_folder_is_ignored()
    {
        File_("one.txt", "a");
        File_("two.txt", "b");
        var vm = Create();
        var raised = 0;
        vm.ItemsLoaded += (_, _) => raised++;

        vm.Navigate(Folder("a"));
        var first = vm.PendingLoad!;
        vm.Navigate(Folder("b"));
        await first;
        await Loaded(vm);

        Assert.Equal(["two.txt"], Names(vm));
        Assert.Equal(1, raised);
    }

    [AvaloniaFact]
    public async Task Empty_folder_says_so()
    {
        var vm = Create();

        vm.SetFolders([Folder("empty")], null);
        await Loaded(vm);

        Assert.Empty(vm.Items);
        Assert.Equal("This folder is empty.", vm.Message);
    }

    [AvaloniaFact]
    public async Task File_changes_are_noticed_while_active()
    {
        File_("a.txt");
        var vm = Create();
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        vm.SetActive(true);
        await Loaded(vm);
        Assert.True(vm.IsWatching);

        File_("new.txt");
        await FileIconCacheTests.Until(() => vm.Items.Any(i => i.Name == "new.txt"));

        Assert.Equal(["a.txt", "new.txt"], Names(vm));
    }

    [AvaloniaFact]
    public async Task Hidden_widget_stops_watching()
    {
        File_("a.txt");
        var vm = Create();
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        Assert.False(vm.IsWatching); // 보이기 전에는 감시하지 않는다

        vm.SetActive(true);
        await Loaded(vm);
        Assert.True(vm.IsWatching);

        vm.SetActive(false);
        Assert.False(vm.IsWatching);
    }

    [AvaloniaFact]
    public async Task Back_forward_and_up_keep_history_and_select_the_child()
    {
        var sub = Folder("sub");
        var vm = Create();
        IReadOnlyList<string> selected = [];
        vm.ItemsLoaded += (_, e) => selected = e.Select;
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        Assert.False(vm.GoBackCommand.CanExecute(null));

        vm.Navigate(sub);
        await Loaded(vm);
        Assert.True(vm.GoBackCommand.CanExecute(null));

        vm.GoBack();
        await Loaded(vm);
        Assert.Equal(_dir, vm.CurrentPath);
        Assert.Equal([sub], selected); // 방금 있던 폴더를 고른다
        Assert.True(vm.GoForwardCommand.CanExecute(null));

        vm.GoForward();
        await Loaded(vm);
        Assert.Equal(sub, vm.CurrentPath);

        vm.GoUp();
        await Loaded(vm);
        Assert.Equal(_dir, vm.CurrentPath);
        Assert.Equal([sub], selected);
    }

    [AvaloniaFact]
    public async Task SetFolders_follows_a_preset_folder()
    {
        var a = Folder("a");
        var b = Folder("b");
        var vm = Create();

        vm.SetFolders([a, b], a);
        await Loaded(vm);
        Assert.Equal(a, vm.CurrentPath);

        vm.SetFolders([a, b], b);
        await Loaded(vm);
        Assert.Equal(b, vm.CurrentPath);
        Assert.Equal(b, vm.CurrentRoot?.Path);
    }

    [AvaloniaFact]
    public async Task Removing_the_open_root_moves_to_the_first_folder()
    {
        var a = Folder("a");
        var b = Folder("b");
        var vm = Create();
        vm.SetFolders([a, b], a);
        await Loaded(vm);

        vm.SetFolders([b], null);
        await Loaded(vm);

        Assert.Equal(b, vm.CurrentPath);
    }

    [AvaloniaFact]
    public void Extension_column_shrinks_on_a_narrow_list()
    {
        var vm = Create();
        Assert.Equal(FileWidgetLayoutDefault, vm.ExtensionColumn); // 목록 너비를 모를 때는 정한 너비 그대로

        vm.ListWidth = 200;
        Assert.Equal(70, vm.ExtensionColumn, 6); // 200 * .35

        vm.ListWidth = 60;
        Assert.Equal(40, vm.ExtensionColumn, 6); // 40 밑으로는 줄이지 않는다

        vm.ListWidth = 1000;
        Assert.Equal(FileWidgetLayoutDefault, vm.ExtensionColumn);
    }

    private const double FileWidgetLayoutDefault = 96;

    [AvaloniaFact]
    public async Task Breadcrumbs_start_at_the_sidebar_folder()
    {
        var root = Folder("docs");
        var child = Folder("docs", "proj", "src");
        var vm = Create();
        vm.SetFolders([root], null);
        await Loaded(vm);

        vm.Navigate(child);
        await Loaded(vm);

        Assert.Equal(["docs", "proj", "src"], vm.Breadcrumbs.Select(b => b.Name));
        Assert.True(vm.Breadcrumbs[0].IsFirst);
        Assert.False(vm.Breadcrumbs[1].IsFirst);
        Assert.Equal(root, vm.Breadcrumbs[0].Path);
        Assert.Equal(child, vm.Breadcrumbs[2].Path);
    }

    [AvaloniaFact]
    public void Invalid_path_shows_an_error_instead_of_throwing()
    {
        var vm = Create();

        vm.Navigate("bad\0path");

        Assert.Null(vm.CurrentPath);
        Assert.Equal("'bad\0path' is not a valid folder path.", vm.Error);
    }

    [AvaloniaFact]
    public async Task Status_text_counts_items_and_selection()
    {
        File_("a.txt");
        var vm = Create();
        vm.SetFolders([_dir], null);
        await Loaded(vm);
        Assert.Equal("1 item", vm.StatusText);

        File_("b.txt");
        File_("c.txt");
        vm.RefreshCommand.Execute(null);
        await Loaded(vm);
        Assert.Equal("3 items", vm.StatusText);

        vm.SelectedCount = 1;
        Assert.Equal("3 items    1 item selected", vm.StatusText);
        vm.SelectedCount = 2;
        Assert.Equal("3 items    2 items selected", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Language_change_rewrites_status_and_message()
    {
        var vm = Create();
        vm.SetFolders([Folder("empty")], null);
        await Loaded(vm);
        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);

            Assert.Equal("이 폴더는 비어 있습니다.", vm.Message);
            Assert.Equal("항목 0개", vm.StatusText);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
        Assert.Equal("This folder is empty.", vm.Message);
    }

    [AvaloniaFact]
    public async Task Sidebar_row_dims_when_the_folder_is_missing()
    {
        var icons = new FileIconCache(new FakeFileIcons());
        var present = new SidebarFolderViewModel(_dir, icons);
        var missing = new SidebarFolderViewModel(Path.Combine(_dir, "nope"), icons);

        await present.Checked;
        await missing.Checked;

        Assert.Equal(1.0, present.RowOpacity);
        Assert.Equal(0.5, missing.RowOpacity);
        Assert.Null(missing.Icon); // 없는 폴더는 아이콘을 요청하지 않는다
        Assert.Equal("nope", missing.Name);
    }

    [AvaloniaFact]
    public void Sort_glyphs_follow_direction()
    {
        var vm = Create();
        Assert.Equal("\uE70E", vm.NameSortGlyph);
        Assert.Equal("", vm.ExtensionSortGlyph);

        vm.SetSort(FileSortColumn.Extension, true);

        Assert.Equal("", vm.NameSortGlyph);
        Assert.Equal("\uE70D", vm.ExtensionSortGlyph);
    }
}
