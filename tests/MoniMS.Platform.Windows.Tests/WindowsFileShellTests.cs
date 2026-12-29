using System.Runtime.InteropServices;
using System.Text;
using MoniMS.Core.Localization;
using MoniMS.Platform.Windows.Desktop;
using MoniMS.Platform.Windows.Files;

namespace MoniMS.Platform.Windows.Tests;

/// <summary>
/// 파일 위젯의 Windows 셸 구현. 실제 클립보드는 사용자 것이고 셸 대화상자는 사람이 닫아야 하므로
/// 순수 함수와 임시 폴더 안의 이름 바꾸기, 아이콘 읽기만 시험한다.
/// </summary>
public sealed class WindowsFileShellTests : IDisposable
{
    private const uint WM_DRAWITEM = 0x002B;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "moniMS-winshell-" + Guid.NewGuid().ToString("N"));

    public WindowsFileShellTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    // ---------- 클립보드 (순수 함수) ----------

    [Fact]
    public void DropFiles_round_trip_keeps_unicode_paths()
    {
        string[] paths = [@"C:\한글\a.txt", @"C:\b c\d.txt"];

        var decoded = FileClipboard.DecodeDropFiles(FileClipboard.EncodeDropFiles(paths));

        Assert.Equal(paths, decoded);
    }

    [Fact]
    public void DropFiles_decode_reads_an_ansi_list()
    {
        var list = Encoding.ASCII.GetBytes(@"C:\a.txt" + "\0" + @"C:\b.txt" + "\0\0");
        var data = new byte[20 + list.Length];
        BitConverter.TryWriteBytes(data.AsSpan(0, 4), 20u); // pFiles, fWide는 0
        list.CopyTo(data, 20);

        Assert.Equal([@"C:\a.txt", @"C:\b.txt"], FileClipboard.DecodeDropFiles(data));
    }

    [Fact]
    public void DropFiles_decode_rejects_garbage()
    {
        Assert.Empty(FileClipboard.DecodeDropFiles([]));
        Assert.Empty(FileClipboard.DecodeDropFiles([1, 2, 3, 4]));

        var outOfRange = FileClipboard.EncodeDropFiles([@"C:\a.txt"]);
        BitConverter.TryWriteBytes(outOfRange.AsSpan(0, 4), (uint)outOfRange.Length + 10);
        Assert.Empty(FileClipboard.DecodeDropFiles(outOfRange));

        var unterminated = new byte[20 + 6];
        BitConverter.TryWriteBytes(unterminated.AsSpan(0, 4), 20u);
        BitConverter.TryWriteBytes(unterminated.AsSpan(16, 4), 1);
        Encoding.Unicode.GetBytes("abc").CopyTo(unterminated, 20); // NUL이 없다
        Assert.Empty(FileClipboard.DecodeDropFiles(unterminated));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(5, false)]
    [InlineData(3, false)]
    public void Only_a_pure_move_effect_is_a_cut(int effect, bool cut) =>
        Assert.Equal(cut, FileClipboard.IsCut(effect));

    [Fact]
    public void Clipboard_owner_window_is_created_once_and_destroyed_on_dispose()
    {
        var shell = new WindowsFileShell();

        var owner = shell.EnsureClipboardOwner();

        Assert.NotEqual(0, owner);
        Assert.True(IsWindow(owner));
        Assert.Equal(owner, shell.EnsureClipboardOwner());

        shell.Dispose();

        Assert.False(IsWindow(owner));
        shell.Dispose(); // 두 번 불러도 안전하다
    }

    [Fact]
    public void Disposing_without_clipboard_use_does_not_throw()
    {
        var shell = new WindowsFileShell();

        shell.Dispose();
        shell.Dispose();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint hwnd);

    // ---------- 이름 바꾸기 (임시 폴더) ----------

    [Fact]
    public void Rename_changes_only_case()
    {
        var path = Path.Combine(_root, "a.txt");
        File.WriteAllText(path, "x");

        var target = new WindowsFileShell().Rename(path, "A.txt");

        Assert.Equal(Path.Combine(_root, "A.txt"), target);
        Assert.Equal(["A.txt"], Directory.GetFiles(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void Rename_to_an_existing_name_throws_a_translated_IOException()
    {
        var path = Path.Combine(_root, "a.txt");
        File.WriteAllText(path, "x");
        File.WriteAllText(Path.Combine(_root, "b.txt"), "y");

        var ex = Assert.Throws<IOException>(() => new WindowsFileShell().Rename(path, "b.txt"));

        Assert.Equal(Localizer.Instance.Format("File.Error.Exists", "b.txt"), ex.Message);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Rename_of_a_missing_item_throws_a_translated_IOException()
    {
        var ex = Assert.Throws<IOException>(() => new WindowsFileShell().Rename(Path.Combine(_root, "none.txt"), "x.txt"));

        Assert.Equal(Localizer.Instance["File.Error.Gone"], ex.Message);
    }

    // ---------- 아이콘 ----------

    [Fact]
    public void Premultiply_scales_colors_by_alpha()
    {
        byte[] pixels = [200, 100, 50, 128, 10, 20, 30, 255, 90, 90, 90, 0];

        IconPixels.Premultiply(pixels);

        Assert.Equal([100, 50, 25, 128, 10, 20, 30, 255, 0, 0, 0, 0], pixels);
    }

    [Fact]
    public void Mask_is_used_only_when_every_alpha_is_zero()
    {
        // 마스크: 검정(0)이면 불투명, 흰색이면 투명
        byte[] mask = [0, 0, 0, 0, 255, 255, 255, 0];

        byte[] noAlpha = [1, 2, 3, 0, 4, 5, 6, 0];
        IconPixels.ApplyMaskIfOpaqueMissing(noAlpha, mask);
        Assert.Equal([1, 2, 3, 255, 4, 5, 6, 0], noAlpha);

        byte[] hasAlpha = [1, 2, 3, 0, 4, 5, 6, 77];
        IconPixels.ApplyMaskIfOpaqueMissing(hasAlpha, mask);
        Assert.Equal([1, 2, 3, 0, 4, 5, 6, 77], hasAlpha);
    }

    [Fact]
    public void Plain_files_share_one_icon_per_extension()
    {
        using var icons = new WindowsFileIconSource();

        var a = icons.CreateRequest(@"C:\x\a.txt", isFolder: false, FileAttributes.Normal);
        var b = icons.CreateRequest(@"D:\y\b.TXT", isFolder: false, FileAttributes.Normal);

        Assert.Equal(a.Key, b.Key);
        Assert.False(a.PerFile);
        Assert.False(b.PerFile);
    }

    [Fact]
    public void Executables_and_system_folders_have_their_own_icon()
    {
        using var icons = new WindowsFileIconSource();

        var exe = icons.CreateRequest(@"C:\x\a.exe", isFolder: false, FileAttributes.Normal);
        var documents = icons.CreateRequest(@"C:\Users\me\Documents", isFolder: true, FileAttributes.Directory | FileAttributes.ReadOnly);
        var plain = icons.CreateRequest(@"C:\x\folder", isFolder: true, FileAttributes.Directory);

        Assert.True(exe.PerFile);
        Assert.True(documents.PerFile);
        Assert.False(plain.PerFile);
        Assert.NotEqual(exe.Key, documents.Key);
    }

    [Fact]
    public async Task A_folder_icon_has_square_pixels()
    {
        using var icons = new WindowsFileIconSource();
        var request = icons.CreateRequest(Path.Combine(_root, "f"), isFolder: true, FileAttributes.Directory);

        var pixels = await icons.LoadAsync(request);

        Assert.NotNull(pixels);
        Assert.True(pixels.Width > 0);
        Assert.Equal(pixels.Width, pixels.Height);
        Assert.Equal(pixels.Width * pixels.Height * 4, pixels.Bgra.Length);
    }

    [Fact]
    public async Task Loading_after_dispose_completes_with_null()
    {
        var icons = new WindowsFileIconSource();
        var request = icons.CreateRequest(@"C:\x\a.txt", isFolder: false, FileAttributes.Normal);
        icons.Dispose();

        Assert.Null(await icons.LoadAsync(request).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    // ---------- 창 메시지 ----------

    [Fact]
    public void Menu_messages_are_ignored_when_no_menu_is_open()
    {
        using var platform = new WindowsWidgetWindowPlatform();

        Assert.Null(platform.ProcessMessage(0, WM_DRAWITEM, 0, 0));
    }
}
