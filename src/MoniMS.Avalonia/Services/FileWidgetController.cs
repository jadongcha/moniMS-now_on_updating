using Microsoft.Extensions.Logging;
using MoniMS.Core.Files;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 파일 위젯의 레이아웃 상태. 현재 레이아웃의 원본은 AppSettings.FileWidget.
/// 폴더를 하나도 고르지 않았으면 창을 띄우지 않는다 (창은 세션 3에서 생긴다).
/// </summary>
public sealed class FileWidgetController(ISettingsStore settings, ILogger<FileWidgetController> logger) : IFileWidgetHost
{
    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public FileWidgetLayout Layout => settings.Current.FileWidget;

    public bool IsEditMode { get; private set; }

    public FileWidgetLayout GetCurrentLayout() => Layout.Clone();

    public void ApplyLayout(FileWidgetLayout layout) => Commit(layout.Clone());

    /// <summary>현재 레이아웃 일부만 바꿀 때.</summary>
    public void Update(Action<FileWidgetLayout> change)
    {
        var copy = Layout.Clone();
        change(copy);
        Commit(copy);
    }

    /// <summary>폴더를 왼쪽 목록에 더한다 (이미 있으면 건너뜀). 처음 고른 폴더면 위젯을 보이게 하고 그 폴더를 연다.</summary>
    public void AddFolders(IEnumerable<string> folders) => Update(l =>
    {
        var first = !l.HasFolders;
        foreach (var folder in folders.Select(FileTransferRules.Normalize))
        {
            if (!l.Folders.Any(f => FileTransferRules.PathsEqual(f, folder)))
                l.Folders.Add(folder);
        }
        if (first && l.HasFolders)
        {
            l.Visible = true;
            l.CurrentFolder = l.Folders[0];
        }
    });

    public void RemoveFolder(string folder) => Update(l => l.Folders.RemoveAll(f => FileTransferRules.PathsEqual(f, folder)));

    public bool ContainsFolder(string folder) => Layout.Folders.Any(f => FileTransferRules.PathsEqual(f, folder));

    public void SetEditMode(bool enabled)
    {
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Commit(FileWidgetLayout layout)
    {
        settings.Current.FileWidget = layout;
        settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>위젯 창에 레이아웃을 반영한다. 창은 세션 3에서 생긴다.</summary>
    private void ApplyToWindow()
    {
        logger.LogDebug("File widget layout changed (no window yet)");
    }
}
