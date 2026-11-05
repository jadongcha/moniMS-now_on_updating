using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.Files;
using MoniMS.Platform.Windows.Files;

namespace MoniMS.Platform.Windows.Tests;

/// <summary>파일 위젯의 규칙 중 Windows 경로·속성·파일 탐색기 순서에 기대는 것.</summary>
public sealed class WindowsFileRulesTests
{
    private static readonly ShellNameComparer Names = new();

    private static FileEntry File_(string name) => new(@"C:\x\" + name, isFolder: false, FileAttributes.Normal);

    private static FileEntry Folder(string name) => new(@"C:\x\" + name, isFolder: true, FileAttributes.Directory);

    // ---------- 파일 탐색기 순서 ----------

    [Fact]
    public void Windows_uses_the_file_explorer_comparer()
    {
        using var provider = new ServiceCollection().AddLogging().AddWindowsPlatform().BuildServiceProvider();
        Assert.IsType<ShellNameComparer>(provider.GetRequiredService<IFileNameComparer>());
    }

    [Fact]
    public void Sorts_folders_first_and_numbers_by_value_like_file_explorer()
    {
        FileEntry[] entries = [File_("file10.txt"), Folder("zeta"), File_("File2.txt"), File_("b.md"), Folder("Alpha")];

        var byName = FolderReader.Sort(entries, FileSortColumn.Name, descending: false, Names).Select(e => e.Name);
        Assert.Equal(["Alpha", "zeta", "b.md", "File2.txt", "file10.txt"], byName);

        var byNameDesc = FolderReader.Sort(entries, FileSortColumn.Name, descending: true, Names).Select(e => e.Name);
        Assert.Equal(["zeta", "Alpha", "file10.txt", "File2.txt", "b.md"], byNameDesc); // 폴더는 여전히 위
    }

    [Fact]
    public void Sorts_by_extension_then_name()
    {
        FileEntry[] entries = [File_("b.txt"), File_("a.txt"), File_("z.md"), File_("noext"), Folder("dir")];

        var byExt = FolderReader.Sort(entries, FileSortColumn.Extension, descending: false, Names).Select(e => e.Name);

        Assert.Equal(["dir", "noext", "z.md", "a.txt", "b.txt"], byExt);
    }

    [Fact]
    public void Sort_order_is_total_even_when_names_compare_equal()
    {
        FileEntry[] entries = [File_("file1.txt"), File_("file01.txt")];
        var a = FolderReader.Sort(entries, FileSortColumn.Name, false, Names).Select(e => e.Name).ToList();
        var b = FolderReader.Sort(entries.Reverse(), FileSortColumn.Name, false, Names).Select(e => e.Name).ToList();
        Assert.Equal(a, b);
    }
}
