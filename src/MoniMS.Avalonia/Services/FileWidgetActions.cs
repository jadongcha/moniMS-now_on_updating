using System.Runtime.InteropServices;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Services;

/// <summary>이름 바꾸기를 확정한 결과: 입력 상자를 닫을지, 계속 고치게 할지.</summary>
public enum RenameOutcome
{
    Finished,
    KeepEditing,
}

/// <summary>
/// 파일 동작 (열기·복사·붙여넣기·삭제·새 폴더·이름 바꾸기 …). 창과 분리해서 화면 없이 테스트한다.
/// 실패는 상태 표시줄(vm.ShowError)로 보내고 밖으로 던지지 않는다. 사용자가 취소한 것(OperationCanceledException)은 조용히 넘어간다.
/// 클립보드를 쓰는 호출은 UI 스레드에서 해야 하므로 여기서는 ConfigureAwait(false)를 쓰지 않는다.
/// 플랫폼이 파일 동작을 지원하지 않으면(CanAct가 false) 폴더 이동 외에는 아무것도 하지 않는다.
/// </summary>
public sealed class FileWidgetActions(FileWidgetViewModel vm, IFileShell shell, IDialogService dialogs,
    IFileSidebar sidebar, IPlatformCapabilities capabilities, Func<nint> owner)
{
    /// <summary>이만큼보다 많은 항목을 한꺼번에 열려면 먼저 묻는다.</summary>
    public const int ConfirmOpenCount = 15;

    public IFileSidebar Sidebar { get; } = sidebar;

    public bool CanAct => capabilities.SupportsFileActions;

    private static Localizer L => Localizer.Instance;

    // ================= 열기 =================

    /// <summary>폴더 하나면 위젯 안에서 연다. 그 밖에는 폴더는 파일 관리자로, 파일은 기본 프로그램으로.</summary>
    public async Task OpenAsync(IReadOnlyList<FileItemViewModel> items)
    {
        if (items.Count == 0)
            return;
        if (items is [{ IsFolder: true } folder])
        {
            vm.Navigate(folder.Path);
            return;
        }
        if (!CanAct)
            return;
        if (items.Count > ConfirmOpenCount)
        {
            var confirmed = false;
            await GuardAsync(async () => confirmed = await dialogs.ConfirmAsync(L.Format("File.Confirm.OpenMany", items.Count)));
            if (!confirmed)
                return;
        }
        foreach (var item in items)
        {
            await GuardAsync(() => item.IsFolder ? shell.OpenFolderAsync(item.Path) : shell.OpenAsync(item.Path, owner()));
        }
    }

    public Task OpenWithAsync(FileItemViewModel item) => CanAct ? GuardAsync(() => shell.OpenWithAsync(item.Path, owner())) : Task.CompletedTask;

    public Task OpenFolderAsync(string folder) => CanAct ? GuardAsync(() => shell.OpenFolderAsync(folder)) : Task.CompletedTask;

    public Task RevealAsync(string path) => CanAct ? GuardAsync(() => shell.RevealAsync(path)) : Task.CompletedTask;

    // ================= 클립보드 =================

    public void Copy(IReadOnlyList<FileItemViewModel> items, bool cut)
    {
        if (!CanAct || items.Count == 0)
            return;
        var paths = items.Select(i => i.Path).ToList();
        Run(() => shell.SetClipboard(paths, cut), clipboard: true);
    }

    public void CopyAsPath(IEnumerable<string> paths)
    {
        if (!CanAct)
            return;
        var list = paths.ToList();
        if (list.Count > 0)
            Run(() => shell.CopyPaths(list), clipboard: true);
    }

    /// <summary>붙여 넣을 파일이 클립보드에 있는지 (메뉴 항목을 켜고 끄는 데).</summary>
    public bool ClipboardHasFiles()
    {
        if (!CanAct)
            return false;
        try
        {
            return shell.ClipboardHasFiles();
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return false;
        }
    }

    public async Task PasteAsync(string? targetFolder)
    {
        if (!CanAct || targetFolder is null || !vm.CanUseCurrentFolder && FileTransferRules.PathsEqual(targetFolder, vm.CurrentPath))
            return;
        IReadOnlyList<string> paths;
        bool cut;
        try
        {
            (paths, cut) = shell.GetClipboard();
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            Report(ex, clipboard: true);
            return;
        }
        if (paths.Count == 0)
            return;
        var action = FileTransferRules.ForPaste(paths, targetFolder, cut);
        if (action == TransferAction.None)
        {
            if (FileTransferRules.IntoItself(paths, targetFolder))
                vm.ShowError(L["File.Error.IntoItself"]);
            return;
        }
        await GuardAsync(async () =>
        {
            if (await shell.TransferAsync(paths, targetFolder, action, owner()) && cut)
                shell.ClearClipboardIfStill(paths); // 잘라내기는 한 번만 붙여 넣는다 (파일 탐색기처럼)
        });
    }

    // ================= 삭제 · 새 폴더 · 폴더 추가 · 속성 =================

    public Task DeleteAsync(IReadOnlyList<FileItemViewModel> items, bool permanently)
    {
        if (!CanAct || items.Count == 0)
            return Task.CompletedTask;
        var paths = items.Select(i => i.Path).ToList();
        return GuardAsync(() => shell.DeleteAsync(paths, permanently, owner()));
    }

    /// <summary>지금 폴더에 새 폴더를 만들고 이름 바꾸기를 시작한다.</summary>
    public async Task NewFolderAsync()
    {
        if (!CanAct || !vm.CanUseCurrentFolder || vm.CurrentPath is not { } folder)
            return;
        try
        {
            var path = Path.Combine(folder, FolderReader.UniqueName(folder, L["File.NewFolder"]));
            Directory.CreateDirectory(path);
            await vm.ReloadAndSelectAsync([path], rename: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.ShowError(L.Format("File.Error.NewFolder", ex.Message));
        }
    }

    /// <summary>왼쪽 목록에 폴더를 더한다 (리눅스에서도 된다).</summary>
    public Task AddFoldersAsync() => GuardAsync(async () =>
    {
        var folders = await dialogs.PickFoldersAsync();
        if (folders.Count > 0)
            Sidebar.AddFolders(folders);
    });

    public void ShowProperties(IReadOnlyList<string> paths)
    {
        if (CanAct && paths.Count > 0)
            Run(() => shell.ShowProperties(owner(), paths));
    }

    // ================= 이름 바꾸기 · 옮기기 =================

    /// <summary>
    /// 이름 바꾸기를 확정한다. 입력 상자는 Finished면 닫고 KeepEditing이면 계속 고치게 둔다.
    /// 잘못된 이름·거절·실패는 Enter로 확정했을 때만 계속 고치게 하고, 다른 곳을 눌러 확정했으면 취소한다.
    /// </summary>
    public async Task<RenameOutcome> CommitRenameAsync(FileItemViewModel item, string text, bool fromEnter)
    {
        var retry = fromEnter ? RenameOutcome.KeepEditing : RenameOutcome.Finished;
        if (!CanAct)
            return RenameOutcome.Finished;
        var error = FolderReader.ValidateName(text, out var name);
        if (error is null && name == item.Name)
            return RenameOutcome.Finished;
        if (error is not null)
        {
            vm.ShowError(error);
            return retry;
        }
        try
        {
            if (!item.IsFolder &&
                !string.Equals(Path.GetExtension(name), Path.GetExtension(item.Name), StringComparison.OrdinalIgnoreCase) &&
                !await dialogs.ConfirmAsync(L["File.Confirm.Extension"], warning: true))
                return retry;
            var renamed = shell.Rename(item.Path, name);
            item.IsRenaming = false;
            await vm.ReloadAndSelectAsync([renamed]);
            return RenameOutcome.Finished;
        }
        catch (OperationCanceledException)
        {
            return retry;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            vm.ShowError(ex.Message);
            return retry;
        }
    }

    /// <summary>끌어 놓거나 붙여 넣은 파일을 옮기거나 복사한다 (Windows 파일 작업).</summary>
    public Task TransferAsync(IReadOnlyList<string> paths, string target, TransferAction action)
    {
        if (!CanAct || paths.Count == 0 || action == TransferAction.None)
            return Task.CompletedTask;
        return GuardAsync(() => shell.TransferAsync(paths, target, action, owner()));
    }

    // ================= OS의 원래 우클릭 메뉴 =================

    /// <summary>OS의 원래 메뉴를 항목 위에 연다. x, y는 화면 픽셀. handleVerb가 true를 돌려주면 OS에 넘기지 않는다.</summary>
    public void ShowItemsMenu(IReadOnlyList<FileItemViewModel> items, int x, int y, bool extended, Func<string, bool>? handleVerb)
    {
        if (!CanAct || items.Count == 0)
            return;
        var paths = items.Select(i => i.Path).ToList();
        Run(() => shell.ShowItemsMenu(owner(), paths, x, y, extended, handleVerb));
    }

    public void ShowFolderMenu(string folder, int x, int y, bool extended)
    {
        if (CanAct)
            Run(() => shell.ShowFolderMenu(owner(), folder, x, y, extended));
    }

    // ================= 도우미 =================

    /// <summary>메뉴·단축키 동작의 예외를 상태 표시줄로 (위젯이 죽지 않게).</summary>
    public void Run(Action action) => Run(action, clipboard: false);

    private void Run(Action action, bool clipboard)
    {
        try
        {
            action();
        }
        catch (OperationCanceledException)
        {
            // 사용자가 취소함
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            Report(ex, clipboard);
        }
    }

    private async Task GuardAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // 사용자가 취소함
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            Report(ex, clipboard: false);
        }
    }

    private void Report(Exception ex, bool clipboard) =>
        vm.ShowError(clipboard ? L.Format("File.Error.Clipboard", ex.Message) : ex.Message);

    /// <summary>파일 동작에서 흔히 나는 실패 (COMException과 Win32Exception은 ExternalException).</summary>
    private static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or ExternalException;
}
