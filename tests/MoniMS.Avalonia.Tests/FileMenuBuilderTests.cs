using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

/// <summary>우클릭 메뉴의 항목·순서·켜짐 여부 (WPF의 BuildItemMenu 등과 같아야 한다). 화면 없이 시험한다.</summary>
public sealed class FileMenuBuilderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fmb-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileShell _shell = new();
    private readonly FakeSidebar _sidebar = new();
    private readonly List<FileWidgetViewModel> _created = [];

    public FileMenuBuilderTests() => Directory.CreateDirectory(_dir);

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
        public HashSet<string> Contains { get; } = [];
        public List<string> Removed { get; } = [];

        public void AddFolders(IEnumerable<string> folders)
        {
        }

        public void RemoveFolder(string folder) => Removed.Add(folder);

        public bool ContainsFolder(string folder) => Contains.Contains(folder);
    }

    private static readonly string[] SidebarKeys = ["Open", "OpenInExplorer", "PasteIntoFolder", "RemoveFromSidebar", "AddFolder", "Properties"];

    private static string L(string key) => Localizer.Instance["File.Menu." + key];

    private string Folder(string name)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private string File_(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, "x");
        return path;
    }

    private async Task<(FileWidgetViewModel Vm, FileMenuBuilder Menu)> Create(bool canAct = true)
    {
        var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), _shell, NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance);
        _created.Add(vm);
        vm.SetFolders([_dir], null);
        await vm.PendingLoad!;
        var actions = new FileWidgetActions(vm, _shell, new FakeDialogs(), _sidebar, new FakeCapabilities(canAct), () => 0);
        return (vm, new FileMenuBuilder(vm, actions));
    }

    private static FileItemViewModel Item(FileWidgetViewModel vm, string name) => vm.Items.First(i => i.Name == name);

    /// <summary>글자만 순서대로 (구분선은 "-").</summary>
    private static string[] Texts(IReadOnlyList<FileMenuEntry> entries) =>
        [.. entries.Select(e => e.Run is null && e.Children is null ? "-" : e.Text)];

    private static FileMenuEntry Entry(IReadOnlyList<FileMenuEntry> entries, string text) => entries.Single(e => e.Text == text);

    [AvaloniaFact]
    public async Task Single_file_menu_matches_wpf()
    {
        File_("a.txt");
        var (vm, menu) = await Create();

        var entries = menu.ForItems([Item(vm, "a.txt")], _ => { }, () => { });

        Assert.Equal(
        [
            L("Open"), L("OpenWith"), L("ShowInExplorer"), "-",
            L("Cut"), L("Copy"), L("CopyAsPath"), "-",
            L("Rename"), L("Delete"), "-",
            L("Properties"), "-",
            L("ShowMore"),
        ], Texts(entries));
        Assert.True(Entry(entries, L("Rename")).Enabled);
        Assert.True(Entry(entries, L("Open")).Bold);
        Assert.Equal("Enter", Entry(entries, L("Open")).Gesture);
        Assert.Equal("\uE8E5", Entry(entries, L("Open")).Glyph);
        Assert.Equal("F2", Entry(entries, L("Rename")).Gesture);
        Assert.Equal("Ctrl+Shift+C", Entry(entries, L("CopyAsPath")).Gesture);
        Assert.Equal("Shift+F10", Entry(entries, L("ShowMore")).Gesture);
    }

    [AvaloniaFact]
    public async Task Single_folder_menu_offers_paste_and_sidebar()
    {
        var sub = Folder("sub");
        var (vm, menu) = await Create();
        var item = Item(vm, "sub");

        var entries = menu.ForItems([item], _ => { }, () => { });
        Assert.Equal(
        [
            L("Open"), L("OpenInExplorer"), "-",
            L("Cut"), L("Copy"), L("PasteIntoFolder"), L("CopyAsPath"), "-",
            L("Rename"), L("Delete"), "-",
            L("AddToSidebar"), L("Properties"), "-",
            L("ShowMore"),
        ], Texts(entries));
        Assert.False(Entry(entries, L("PasteIntoFolder")).Enabled); // 클립보드가 비어 있다

        _shell.ClipboardPaths = [Path.Combine(_dir, "x")];
        _sidebar.Contains.Add(sub);
        entries = menu.ForItems([item], _ => { }, () => { });
        Assert.True(Entry(entries, L("PasteIntoFolder")).Enabled);
        Assert.DoesNotContain(L("AddToSidebar"), Texts(entries));
        Entry(entries, L("RemoveFromSidebar")).Run!();
        Assert.Equal([sub], _sidebar.Removed);
    }

    [AvaloniaFact]
    public async Task Multiple_items_disable_rename()
    {
        File_("a.txt");
        File_("b.txt");
        var (vm, menu) = await Create();

        var entries = menu.ForItems([Item(vm, "a.txt"), Item(vm, "b.txt")], _ => { }, () => { });

        Assert.False(Entry(entries, L("Rename")).Enabled);
        Assert.DoesNotContain(L("OpenWith"), Texts(entries));
        Assert.DoesNotContain(L("ShowInExplorer"), Texts(entries));
    }

    [AvaloniaFact]
    public async Task Paste_is_disabled_without_files_on_the_clipboard()
    {
        File_("a.txt");
        var (_, menu) = await Create();

        var empty = menu.ForBackground(() => { }, () => { });
        Assert.False(Entry(empty, L("Paste")).Enabled);

        _shell.ClipboardPaths = [Path.Combine(_dir, "a.txt")];
        var full = menu.ForBackground(() => { }, () => { });
        Assert.True(Entry(full, L("Paste")).Enabled);
    }

    [AvaloniaFact]
    public async Task Sort_submenu_checks_the_current_order()
    {
        var (vm, menu) = await Create();
        vm.SetSort(FileSortColumn.Extension, descending: true);

        var sort = Entry(menu.ForBackground(() => { }, () => { }), L("SortBy"));

        Assert.Equal([L("Sort.Name"), L("Sort.Extension"), "-", L("Sort.Ascending"), L("Sort.Descending")], Texts(sort.Children!));
        var children = sort.Children!;
        Assert.False(children[0].Checked);
        Assert.True(children[1].Checked);
        Assert.False(children[3].Checked);
        Assert.True(children[4].Checked);

        children[0].Run!(); // 이름순으로 바꾸면 방향은 그대로
        Assert.Equal(FileSortColumn.Name, vm.SortBy);
        Assert.True(vm.SortDescending);
    }

    [AvaloniaFact]
    public async Task Background_menu_is_disabled_on_an_unreadable_folder()
    {
        var (vm, menu) = await Create();
        vm.Navigate(Path.Combine(_dir, "missing"));
        await vm.PendingLoad!;
        Assert.NotNull(vm.Message);
        _shell.ClipboardPaths = [Path.Combine(_dir, "x")];

        var entries = menu.ForBackground(() => { }, () => { });

        foreach (var key in new[] { "Paste", "NewFolder", "OpenInExplorer", "Properties", "ShowMore" })
            Assert.False(Entry(entries, L(key)).Enabled, key);
        Assert.True(Entry(entries, L("Refresh")).Enabled);
        Assert.True(Entry(entries, L("SortBy")).Enabled);
    }

    [AvaloniaFact]
    public async Task Missing_sidebar_folder_only_allows_remove()
    {
        var (_, menu) = await Create();
        var folder = new SidebarFolderViewModel(Path.Combine(_dir, "gone"));
        await folder.Checked;
        _shell.ClipboardPaths = [Path.Combine(_dir, "x")];

        var entries = menu.ForSidebar(folder);

        Assert.Equal([L("Open"), L("OpenInExplorer"), L("PasteIntoFolder"), "-", L("RemoveFromSidebar"), L("AddFolder"), "-", L("Properties")],
            Texts(entries));
        Assert.Equal(
            [false, false, false, true, true, false],
            SidebarKeys.Select(k => Entry(entries, L(k)).Enabled).ToArray());
        Assert.Equal([L("AddFolder")], Texts(menu.ForSidebarBackground()));
    }

    [AvaloniaFact]
    public async Task Linux_menu_keeps_only_browsing()
    {
        File_("a.txt");
        Folder("sub");
        var (vm, menu) = await Create(canAct: false);

        Assert.Empty(menu.ForItems([Item(vm, "a.txt")], _ => { }, () => { }));
        Assert.Equal([L("Open"), "-", L("AddToSidebar")], Texts(menu.ForItems([Item(vm, "sub")], _ => { }, () => { })));
        Assert.Equal([L("SortBy"), L("Refresh")], Texts(menu.ForBackground(() => { }, () => { })));

        var folder = new SidebarFolderViewModel(_dir);
        await folder.Checked;
        Assert.Equal([L("Open"), "-", L("RemoveFromSidebar"), L("AddFolder")], Texts(menu.ForSidebar(folder)));
    }
}
