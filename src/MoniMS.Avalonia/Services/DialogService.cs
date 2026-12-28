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
        await ShowAsync(dialog, FindOwner(), () => dialog.Result);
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
}
