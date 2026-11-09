using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Services;

/// <summary>메뉴 한 줄. Run이 null이고 Children도 없으면 구분선이다. Checked가 null이 아니면 체크 표시를 켜고 끈다.</summary>
public sealed record FileMenuEntry(string Text, string Glyph, Action? Run, string? Gesture = null, bool Enabled = true,
    bool Bold = false, bool? Checked = null, IReadOnlyList<FileMenuEntry>? Children = null)
{
    public static readonly FileMenuEntry Separator = new("", "", null);

    public bool IsSeparator => Run is null && Children is null;
}

/// <summary>
/// 우클릭 메뉴의 항목 (WPF BuildItemMenu, BuildBackgroundMenu, BuildSidebarMenu, BuildSidebarBackgroundMenu와 같은 항목·순서·아이콘·단축키 표시).
/// 화면 없이 시험할 수 있게 항목만 만들고, 이를 MenuItem으로 바꾸는 일은 창이 한다. 메뉴는 열 때마다 새로 만든다(언어·클립보드 상태가 최신).
/// 플랫폼이 파일 동작을 지원하지 않으면(CanAct가 false) 폴더 열기, 정렬, 새로 고침, 왼쪽 목록 관련 항목만 남긴다.
/// </summary>
public sealed class FileMenuBuilder(FileWidgetViewModel vm, FileWidgetActions actions)
{
    private static Localizer Loc => Localizer.Instance;

    private static string T(string key) => Loc["File.Menu." + key];

    /// <param name="beginRename">창 안에서 이름 바꾸기를 시작한다.</param>
    /// <param name="showClassic">OS의 원래 우클릭 메뉴를 연다.</param>
    public IReadOnlyList<FileMenuEntry> ForItems(IReadOnlyList<FileItemViewModel> items, Action<FileItemViewModel> beginRename, Action showClassic)
    {
        var single = items.Count == 1 ? items[0] : null;
        var paths = items.Select(i => i.Path).ToList();
        var list = new List<FileMenuEntry>();
        var can = actions.CanAct;

        // 폴더 하나는 위젯 안에서 열 수 있으니 플랫폼과 상관없이 남긴다
        if (can || single is { IsFolder: true })
            list.Add(new(T("Open"), "\uE8E5", () => _ = actions.OpenAsync(items), "Enter", Bold: true));
        if (can)
        {
            if (single is { IsFolder: false })
                list.Add(new(T("OpenWith"), "\uE7AC", () => _ = actions.OpenWithAsync(single)));
            if (single is { IsFolder: true })
                list.Add(new(T("OpenInExplorer"), "\uEC50", () => _ = actions.OpenFolderAsync(single.Path)));
            else if (single is not null)
                list.Add(new(T("ShowInExplorer"), "\uE838", () => _ = actions.RevealAsync(single.Path)));
            list.Add(FileMenuEntry.Separator);

            list.Add(new(T("Cut"), "\uE8C6", () => actions.Copy(items, cut: true), "Ctrl+X"));
            list.Add(new(T("Copy"), "\uE8C8", () => actions.Copy(items, cut: false), "Ctrl+C"));
            if (single is { IsFolder: true })
                list.Add(new(T("PasteIntoFolder"), "\uE77F", () => _ = actions.PasteAsync(single.Path), Enabled: actions.ClipboardHasFiles()));
            list.Add(new(T("CopyAsPath"), "\uE71B", () => actions.CopyAsPath(paths), "Ctrl+Shift+C"));
            list.Add(FileMenuEntry.Separator);

            list.Add(new(T("Rename"), "\uE8AC", () => beginRename(single!), "F2", Enabled: single is not null));
            list.Add(new(T("Delete"), "\uE74D", () => _ = actions.DeleteAsync(items, permanently: false), "Delete"));
            list.Add(FileMenuEntry.Separator);
        }

        list.Add(FileMenuEntry.Separator); // 앞에 이미 구분선이 있으면 Tidy가 하나로 합친다
        if (single is { IsFolder: true })
        {
            list.Add(actions.Sidebar.ContainsFolder(single.Path)
                ? new(T("RemoveFromSidebar"), "\uE77A", () => actions.Sidebar.RemoveFolder(single.Path))
                : new(T("AddToSidebar"), "\uE718", () => actions.Sidebar.AddFolders([single.Path])));
        }
        if (can)
        {
            list.Add(new(T("Properties"), "\uE946", () => actions.ShowProperties(paths), "Alt+Enter"));
            list.Add(FileMenuEntry.Separator);
            list.Add(new(T("ShowMore"), "\uE712", showClassic, "Shift+F10"));
        }
        return Tidy(list);
    }

    /// <param name="newFolder">새 폴더를 만들고 이름 바꾸기를 시작한다 (창이 맡는 동작).</param>
    public IReadOnlyList<FileMenuEntry> ForBackground(Action newFolder, Action showClassic)
    {
        var hasFolder = vm.CurrentPath is not null && vm.Message is null;
        var list = new List<FileMenuEntry>
        {
            new(T("SortBy"), "\uE8CB", null, Children:
            [
                Check(T("Sort.Name"), vm.SortBy == FileSortColumn.Name, () => vm.SetSort(FileSortColumn.Name, vm.SortDescending)),
                Check(T("Sort.Extension"), vm.SortBy == FileSortColumn.Extension, () => vm.SetSort(FileSortColumn.Extension, vm.SortDescending)),
                FileMenuEntry.Separator,
                Check(T("Sort.Ascending"), !vm.SortDescending, () => vm.SetSort(vm.SortBy, false)),
                Check(T("Sort.Descending"), vm.SortDescending, () => vm.SetSort(vm.SortBy, true)),
            ]),
            new(T("Refresh"), "\uE72C", vm.Refresh, "F5"),
        };
        if (actions.CanAct)
        {
            list.Add(FileMenuEntry.Separator);
            list.Add(new(T("Paste"), "\uE77F", () => _ = actions.PasteAsync(vm.CurrentPath), "Ctrl+V", Enabled: hasFolder && actions.ClipboardHasFiles()));
            list.Add(new(T("NewFolder"), "\uE8F4", newFolder, "Ctrl+Shift+N", Enabled: hasFolder));
            list.Add(FileMenuEntry.Separator);
            list.Add(new(T("OpenInExplorer"), "\uEC50", () => _ = actions.OpenFolderAsync(vm.CurrentPath!), Enabled: hasFolder));
            list.Add(new(T("Properties"), "\uE946", () => actions.ShowProperties([vm.CurrentPath!]), "Alt+Enter", Enabled: hasFolder));
            list.Add(FileMenuEntry.Separator);
            list.Add(new(T("ShowMore"), "\uE712", showClassic, "Shift+F10", Enabled: hasFolder));
        }
        return Tidy(list);
    }

    public IReadOnlyList<FileMenuEntry> ForSidebar(SidebarFolderViewModel folder)
    {
        var list = new List<FileMenuEntry>
        {
            new(T("Open"), "\uE838", () => vm.Navigate(folder.Path), Bold: true, Enabled: folder.Exists),
        };
        if (actions.CanAct)
        {
            list.Add(new(T("OpenInExplorer"), "\uEC50", () => _ = actions.OpenFolderAsync(folder.Path), Enabled: folder.Exists));
            list.Add(new(T("PasteIntoFolder"), "\uE77F", () => _ = actions.PasteAsync(folder.Path), Enabled: folder.Exists && actions.ClipboardHasFiles()));
        }
        list.Add(FileMenuEntry.Separator);
        list.Add(new(T("RemoveFromSidebar"), "\uE77A", () => actions.Sidebar.RemoveFolder(folder.Path)));
        list.Add(new(T("AddFolder"), "\uE710", () => _ = actions.AddFoldersAsync()));
        if (actions.CanAct)
        {
            list.Add(FileMenuEntry.Separator);
            list.Add(new(T("Properties"), "\uE946", () => actions.ShowProperties([folder.Path]), Enabled: folder.Exists));
        }
        return Tidy(list);
    }

    public IReadOnlyList<FileMenuEntry> ForSidebarBackground() => [new(T("AddFolder"), "\uE710", () => _ = actions.AddFoldersAsync())];

    private static FileMenuEntry Check(string text, bool isChecked, Action run) => new(text, "", run, Checked: isChecked);

    /// <summary>항목을 뺀 자리에 남은 구분선(맨 앞, 맨 뒤, 연속)을 없앤다.</summary>
    private static List<FileMenuEntry> Tidy(List<FileMenuEntry> list)
    {
        var result = new List<FileMenuEntry>();
        foreach (var entry in list)
        {
            if (entry.IsSeparator && (result.Count == 0 || result[^1].IsSeparator))
                continue;
            result.Add(entry);
        }
        while (result.Count > 0 && result[^1].IsSeparator)
            result.RemoveAt(result.Count - 1);
        return result;
    }
}
