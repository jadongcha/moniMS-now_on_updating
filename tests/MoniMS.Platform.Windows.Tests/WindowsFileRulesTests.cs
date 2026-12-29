using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.Files;
using MoniMS.Platform.Windows.Files;

namespace MoniMS.Platform.Windows.Tests;

/// <summary>파일 위젯의 규칙 중 Windows 경로·속성·파일 탐색기 순서에 기대는 것.</summary>
public sealed class WindowsFileRulesTests : IDisposable
{
    private static readonly ShellNameComparer Names = new();

    private readonly string _root = Path.Combine(Path.GetTempPath(), "moniMS-winfiles-" + Guid.NewGuid().ToString("N"));

    public WindowsFileRulesTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (!Directory.Exists(_root))
            return;
        foreach (var f in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal); // 숨김·시스템 파일도 지울 수 있게
        Directory.Delete(_root, true);
    }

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

    // ---------- 숨김 속성 / 네트워크 경로 ----------

    [Fact]
    public void Lists_files_and_folders_without_hidden_ones()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        File.WriteAllText(Path.Combine(_root, "a.txt"), "a");
        var hidden = Path.Combine(_root, "secret.txt");
        File.WriteAllText(hidden, "s");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        var desktopIni = Path.Combine(_root, "desktop.ini");
        File.WriteAllText(desktopIni, "[.ShellClassInfo]");
        File.SetAttributes(desktopIni, FileAttributes.Hidden | FileAttributes.System);

        var names = FolderReader.List(_root, showHidden: false, showProtected: false).Select(e => (e.Name, e.IsFolder)).Order().ToList();
        Assert.Equal([("a.txt", false), ("sub", true)], names);

        var withHidden = FolderReader.List(_root, showHidden: true, showProtected: false).Select(e => e.Name).Order().ToList();
        Assert.Equal(["a.txt", "secret.txt", "sub"], withHidden);
        Assert.True(FolderReader.List(_root, true, false).Single(e => e.Name == "secret.txt").IsHidden);
    }

    [Theory]
    [InlineData(@"\\nas\share\photos", true)]
    [InlineData(@"\\?\C:\long\path", true)]
    [InlineData(@"C:\Windows", false)]
    [InlineData(@"relative\path", false)]
    public void Recognizes_network_paths_without_touching_the_network(string path, bool expected) =>
        Assert.Equal(expected, FolderReader.IsNetworkPath(path));

    [Fact]
    public void Network_folders_are_assumed_to_exist() =>
        Assert.True(FolderReader.ProbablyExists(@"\\moniMS-test-host-that-does-not-exist\share")); // 묻지 않으므로 바로 끝난다

    // ---------- 끌어 놓기 / 붙여넣기 ----------

    [Theory]
    [InlineData(@"C:\a\x.txt", @"C:\b", false, false, TransferAction.Move)] // 같은 드라이브 = 이동
    [InlineData(@"D:\a\x.txt", @"C:\b", false, false, TransferAction.Copy)] // 다른 드라이브 = 복사
    [InlineData(@"C:\a\x.txt", @"C:\b", true, false, TransferAction.Copy)] // Ctrl = 복사
    [InlineData(@"D:\a\x.txt", @"C:\b", false, true, TransferAction.Move)] // Shift = 이동
    [InlineData(@"C:\a\x.txt", @"C:\a", false, false, TransferAction.None)] // 원래 폴더에 놓기
    [InlineData(@"C:\a\x.txt", @"C:\a\", true, false, TransferAction.Copy)] // 원래 폴더에 Ctrl = 복사본
    [InlineData(@"C:\a", @"C:\a\sub", false, false, TransferAction.None)] // 자기 안으로
    [InlineData(@"C:\a", @"C:\a", true, false, TransferAction.None)]
    [InlineData(@"C:\a", @"C:\ab", false, false, TransferAction.Move)] // 이름만 비슷한 다른 폴더
    public void Drop_follows_file_explorer_rules(string source, string target, bool ctrl, bool shift, TransferAction expected) =>
        Assert.Equal(expected, FileTransferRules.ForDrop([source], target, ctrl, shift));

    [Theory]
    [InlineData(@"C:\a\x.txt", @"C:\b", false, TransferAction.Copy)]
    [InlineData(@"C:\a\x.txt", @"C:\b", true, TransferAction.Move)]
    [InlineData(@"C:\a\x.txt", @"C:\a", false, TransferAction.Copy)] // 같은 폴더에 복사본
    [InlineData(@"C:\a\x.txt", @"C:\a", true, TransferAction.None)]
    [InlineData(@"C:\a", @"C:\a\sub", false, TransferAction.None)]
    public void Paste_copies_or_moves_what_was_cut(string source, string target, bool cut, TransferAction expected) =>
        Assert.Equal(expected, FileTransferRules.ForPaste([source], target, cut));

    [Theory]
    [InlineData(@"C:\Users\me\Docs\a", @"C:\Users\me\Docs", true)]
    [InlineData(@"C:\Users\me\Docs", @"C:\Users\me\Docs\", true)]
    [InlineData(@"C:\Users\me\Docs2", @"C:\Users\me\Docs", false)]
    [InlineData(@"D:\x", @"D:\", true)]
    public void Knows_which_folder_a_path_is_in(string path, string folder, bool expected) =>
        Assert.Equal(expected, FileTransferRules.IsInside(path, folder));
}
