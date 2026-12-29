using Avalonia.Media;
using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>FileWidgetActions가 왼쪽 목록을 고칠 때 쓴다.</summary>
public interface IFileSidebar
{
    void AddFolders(IEnumerable<string> folders);

    void RemoveFolder(string folder);

    bool ContainsFolder(string folder);
}

/// <summary>
/// 파일 위젯 창의 생명주기와 레이아웃 (WPF FileWidgetController를 옮긴 것). 현재 레이아웃의 원본은 AppSettings.FileWidget.
/// 폴더를 하나도 고르지 않았으면 창을 띄우지 않는다.
/// 설정 파일의 위치·크기는 WPF와 같은 DIP이고, 창 위치(물리 픽셀)와는 WidgetPlacement로만 바꾼다.
/// </summary>
public sealed class FileWidgetController : WidgetControllerBase<FileWidgetWindow>, IFileWidgetHost, IFileSidebar
{
    // 클릭하면 활성화돼야 키보드(Enter, Delete, F2, Ctrl+C …)를 받는다. 그래도 항상 맨 아래에 있다.
    private static readonly WidgetWindowOptions WindowOptions = new(Activatable: true);

    private readonly ISettingsStore _settings;
    private readonly IThemeService _theme;
    private readonly FileWidgetViewModel _vm;

    /// <summary>파일 동작 (열기·복사·삭제·이름 바꾸기 …). 창은 이 객체를 통해서만 파일을 건드린다.</summary>
    private readonly FileWidgetActions _actions;

    /// <summary>폴더를 옮겨 다닐 때마다 설정 파일을 쓰지 않도록 잠깐 모았다가 한 번에 저장한다.</summary>
    private readonly DelayedSave _viewSave;

    /// <summary>끄는 동안 위치가 계속 바뀌므로 멈춘 뒤 한 번 저장한다.</summary>
    private readonly DelayedSave _moveSave;

    private bool _disposed;

    public FileWidgetController(ISettingsStore settings, IThemeService theme, FileWidgetViewModel vm, IFileShell shell,
        IDialogService dialogs, IPlatformCapabilities capabilities, IWidgetWindowPlatform platform, ILogger<FileWidgetController> logger)
        : base(platform, theme, WindowOptions, logger)
    {
        _settings = settings;
        _theme = theme;
        _vm = vm;
        _actions = new FileWidgetActions(vm, shell, dialogs, this, capabilities, () => Host?.Handle ?? 0);
        _viewSave = new DelayedSave(_settings.Save) { Delay = TimeSpan.FromSeconds(2) };
        _moveSave = new DelayedSave(SaveMove);
        _vm.StateChanged += OnViewStateChanged;
    }

    /// <summary>레이아웃이나 상태가 바뀔 때마다 (트레이 메뉴/설정 창 갱신용).</summary>
    public event EventHandler? LayoutChanged;

    public FileWidgetLayout Layout => _settings.Current.FileWidget;

    public bool IsEditMode { get; private set; }

    /// <summary>폴더 이동·정렬·열 너비를 저장하기까지 모으는 시간 (테스트에서 줄인다).</summary>
    internal TimeSpan SaveDelay
    {
        get => _viewSave.Delay;
        set => _viewSave.Delay = value;
    }

    /// <summary>테스트용: 지금 창.</summary>
    internal FileWidgetWindow? CurrentWindow => Window;

    /// <summary>테스트용: 저장을 기다리는 중인지.</summary>
    internal bool SavePending => _viewSave.IsPending;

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
        if (!enabled)
            _moveSave.Flush(); // 방금 옮긴 위치를 쓰고, 아래 ApplyToWindow도 그 위치에 놓는다
        IsEditMode = enabled;
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Commit(FileWidgetLayout layout)
    {
        _settings.Current.FileWidget = layout;
        _settings.Save();
        ApplyToWindow();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override FileWidgetWindow CreateWindowCore()
    {
        var window = new FileWidgetWindow(_vm, _actions);
        window.MovedOrResized += OnMovedOrResized;
        return window;
    }

    /// <summary>WPF와 같은 순서: 숨기기 → 크기 → 위치 → 모양·편집 표시 → 보기 상태 → 폴더 → 보이기 → 폴더 지켜보기.</summary>
    protected override void ApplyToWindow()
    {
        if (!IsInitialized)
            return;
        var layout = Layout;
        if (!layout.HasFolders || !layout.Visible)
        {
            Window?.Hide();
            _vm.SetActive(false);
            return;
        }

        var w = EnsureWindow();
        w.Width = Math.Max(FileWidgetLayout.MinWidth, layout.Width);
        w.Height = Math.Max(FileWidgetLayout.MinHeight, layout.Height);
        if (double.IsNaN(layout.Left) || double.IsNaN(layout.Top))
        {
            // 처음: 주 화면 가운데보다 조금 왼쪽 위 (정보 위젯은 오른쪽 위, 아이콘은 왼쪽 끝에 있으므로), DIP
            var primary = WidgetPlacement.Primary(CurrentScreens());
            var work = primary.WorkArea;
            var scale = primary.Scale;
            layout.Left = work.Left / scale + Math.Max(0, work.Width / scale - w.Width) * 0.3;
            layout.Top = work.Top / scale + Math.Max(0, work.Height / scale - w.Height) * 0.3;
            _settings.Save();
        }
        // 모니터 구성이 바뀌어 화면 밖으로 나가는 경우 방지
        PlaceWindow(layout.Left, layout.Top);

        var accent = _theme.GetAccentColor();
        w.ApplyStyle(layout.Style, Color.FromRgb(accent.R, accent.G, accent.B), layout.Opacity);
        w.SetEditMode(IsEditMode);
        _vm.ApplyView(layout.SortBy, layout.SortDescending, layout.ExtensionColumnWidth);
        _vm.SetFolders(layout.Folders, layout.CurrentFolder);
        if (!w.IsVisible)
            w.Show();
        _vm.SetActive(true);
    }

    /// <summary>
    /// 창이 사라졌다 (닫힘, 다시 만들려고 뗌, 컨트롤러 끝). 새 창이 생길 때까지 폴더를 지켜보지 않는다.
    /// 항목은 다음 창에서도 쓰므로 이름 바꾸기 상태를 지운다 (닫히는 창이 확정하지 않게, 새 창에 빈 입력 상자가 뜨지 않게).
    /// </summary>
    protected override void OnWindowGone()
    {
        foreach (var item in _vm.Items)
            item.IsRenaming = false;
        _vm.SetActive(false);
    }

    /// <summary>
    /// 편집 모드에서 옮기거나(끄는 동안 여러 번) 크기를 바꿨다: 레이아웃은 바로 고치고(WPF와 같은 DIP),
    /// 설정 파일은 멈춘 뒤 한 번 쓴다. 우리가 창을 놓는 중이면 무시한다.
    /// </summary>
    private void OnMovedOrResized(object? sender, EventArgs e)
    {
        if (IsPlacing || Window is not { } window)
            return;
        var (left, top) = WidgetPlacement.ToDips(window.Position.X, window.Position.Y, CurrentScreens());
        var l = Layout;
        l.Left = left;
        l.Top = top;
        l.Width = Math.Max(FileWidgetLayout.MinWidth, window.Width);
        l.Height = Math.Max(FileWidgetLayout.MinHeight, window.Height);
        _moveSave.Schedule();
    }

    /// <summary>옮긴 위치·크기를 설정 파일에 쓴다.</summary>
    private void SaveMove()
    {
        _settings.Save();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>위젯 안에서 연 폴더·정렬·열 너비를 기억한다 (다음 실행 때 그대로). 저장은 잠시 뒤 한 번에.</summary>
    private void OnViewStateChanged(object? sender, EventArgs e)
    {
        var l = Layout;
        l.CurrentFolder = _vm.CurrentPath;
        l.SortBy = _vm.SortBy;
        l.SortDescending = _vm.SortDescending;
        l.ExtensionColumnWidth = _vm.ExtensionColumnWidth;
        _viewSave.Schedule();
    }

    public override void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        // 아직 저장하지 않은 폴더 이동과 위젯 이동
        _viewSave.Flush();
        _moveSave.Flush();
        _vm.StateChanged -= OnViewStateChanged;
        base.Dispose();
        _vm.Dispose();
    }
}
