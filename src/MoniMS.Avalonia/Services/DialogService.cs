using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Services;

/// <summary>활성 창 위에 대화상자와 파일/폴더 선택 창을 띄운다.</summary>
public sealed class DialogService : IDialogService
{
    public async Task<bool> ConfirmAsync(string message, bool warning = false)
    {
        var dialog = new ConfirmDialog(message, warning);
        return await ShowAsync(dialog, FindOwner(), () => dialog.Result);
    }

    public async Task ShowErrorAsync(string message)
    {
        var dialog = new ConfirmDialog(message, warning: false, okOnly: true);
        var owner = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? PickErrorOwner(desktop.Windows)
            : null;
        await ShowAsync(dialog, owner, () => dialog.Result);
    }

    public Task<string?> AskTextAsync(string title, string label, string initial)
    {
        var dialog = new InputDialog(title, label, initial);
        return ShowAsync(dialog, FindOwner(), () => dialog.Result);
    }

    public async Task<string?> PickImageAsync()
    {
        if (FindOwner()?.StorageProvider is not { } storage)
            return null;
        var loc = Localizer.Instance;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = loc["Image.Pick.Title"],
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(loc["Image.Pick.Filter"]) { Patterns = ImageStore.SupportedExtensions.Select(e => "*" + e).ToList() },
                new FilePickerFileType(loc["Dialog.AllFiles"]) { Patterns = ["*"] },
            ],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<IReadOnlyList<string>> PickFoldersAsync()
    {
        if (FindOwner()?.StorageProvider is not { } storage)
            return [];
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Localizer.Instance["Folders.Pick.Title"],
            AllowMultiple = true,
        });
        return folders.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    /// <summary>창을 띄우고 닫힐 때 결과를 돌려준다. 소유 창이 없으면 따로 띄우고, 닫힌 뒤 result()로 답을 읽는다.</summary>
    internal static async Task<T?> ShowAsync<T>(Window dialog, Window? owner, Func<T?> result)
    {
        if (owner is not null)
        {
            await dialog.ShowDialog(owner);
            return result();
        }

        // 소유 창이 없으면 다른 창 뒤로 가려져도 찾을 수 있게 작업 표시줄에 보이고 화면 가운데에 띄운다
        dialog.ShowInTaskbar = true;
        dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var tcs = new TaskCompletionSource();
        dialog.Closed += (_, _) => tcs.TrySetResult();
        dialog.Show();
        await tcs.Task;
        return result();
    }

    private static Window? FindOwner()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return null;
        return PickOwner(desktop.Windows, desktop.MainWindow);
    }

    /// <summary>대화상자의 소유 창: 활성 창 → 보이는 주 창 → 보이는 첫 창 → 없음. 숨긴 창은 소유 창이 될 수 없다(Avalonia가 예외를 던진다).</summary>
    internal static Window? PickOwner(IReadOnlyList<Window> windows, Window? main) =>
        windows.FirstOrDefault(w => w.IsActive && w.IsVisible)
        ?? (main is { IsVisible: true } ? main : null)
        ?? windows.FirstOrDefault(w => w.IsVisible);

    /// <summary>
    /// 오류 창의 소유 창: 보이고 최소화되지 않은 설정 창만. 위젯 창은 바탕화면 맨 아래에 있어서 소유 창이 되면
    /// 모달 오류 창이 그 아래로 가라앉아 닫을 수 없다. 없으면 소유 창 없이 띄운다.
    /// </summary>
    internal static Window? PickErrorOwner(IReadOnlyList<Window> windows) =>
        windows.FirstOrDefault(w => w is ManagerWindow { IsVisible: true } && w.WindowState != WindowState.Minimized);
}
