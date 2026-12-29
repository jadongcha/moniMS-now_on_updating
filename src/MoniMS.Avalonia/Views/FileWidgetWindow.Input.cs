using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;

namespace MoniMS.Avalonia.Views;

/// <summary>파일 위젯 창의 마우스·키보드·이름 바꾸기 (WPF FileWidgetWindow의 해당 절을 옮긴 것). 파일을 건드리는 일은 FileWidgetActions가 한다.</summary>
public partial class FileWidgetWindow
{
    /// <summary>마지막으로 누른 줄 (여러 개 선택한 채 놓을 때 이 줄만 선택한다).</summary>
    private FileItemViewModel? _pressedItem;

    /// <summary>여러 개 선택한 항목을 수정 키 없이 눌렀다: 끌지 않고 놓으면 그 항목만 선택한다.</summary>
    private bool _selectOnRelease;

    /// <summary>이름 바꾸기를 확정하는 중. 확인을 기다리는 동안(await)에도 유지해서 두 번 확정하지 않는다.</summary>
    private bool _renameBusy;

    /// <summary>
    /// 글자를 그 항목의 이름으로 채워 준 입력 상자. 상자는 재사용되는 줄 안에 있어서 다른 항목의 글자가 남아 있을 수 있으므로,
    /// 여기 적힌 상자와 항목이 맞을 때만 확정한다.
    /// </summary>
    private (TextBox Box, FileItemViewModel Item)? _preparedRename;

    /// <summary>마지막으로 본 수정 키 상태. 우클릭 메뉴가 열릴 때 Shift를 눌렀는지 알아야 하는데 ContextRequested에는 수정 키가 없다.</summary>
    private KeyModifiers _modifiers;

    private void InitInput()
    {
        // 수정 키는 누르는 순간에 기억한다 (터널링: 다른 컨트롤이 이벤트를 처리해도 놓치지 않게)
        AddHandler(PointerPressedEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        InitMenu();
        InitDrop();
        // 여러 개 선택한 줄을 누르면 목록이 선택을 바꾸기 전에 막아야 하므로 터널링으로 듣는다
        FileList.AddHandler(PointerPressedEvent, OnFilePointerPressed, RoutingStrategies.Tunnel);
        FileList.AddHandler(PointerReleasedEvent, OnFilePointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        // 단축키는 목록이 키를 먹기 전에 받는다 (Alt+←/→ 등)
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            _modifiers = KeyModifiers.None;
            _dragStart = null; // 다른 창으로 넘어가면 누르던 것은 끝난 것으로 본다
            CommitRenameOnDeactivated();
        };
    }

    // ================= 마우스 =================

    private void OnFilePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _pressedItem = null;
        _selectOnRelease = false;
        _dragStart = null;
        if (_vm is null || _actions is null || _editMode || !e.GetCurrentPoint(FileList).Properties.IsLeftButtonPressed)
            return;
        var source = e.Source as Visual;
        if (Inside<TextBox>(source) || Inside<ScrollBar>(source))
            return;
        if (source?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: FileItemViewModel item } container)
        {
            // 빈 곳을 누르면 선택 해제
            FileList.UnselectAll();
            FileList.Focus();
            return;
        }

        if (e.ClickCount == 2)
        {
            e.Handled = true;
            _ = _actions.OpenAsync(container.IsSelected ? SelectedItems() : [item]);
            return;
        }
        _pressedItem = item;
        if (_actions.CanAct)
            _dragStart = (e.GetPosition(FileList), e); // 임계값을 넘으면 이 인자로 끌기를 시작한다
        if (container.IsSelected && FileList.SelectedItems?.Count > 1 && e.KeyModifiers == KeyModifiers.None)
        {
            _selectOnRelease = true;
            e.Handled = true; // 목록이 선택을 하나로 줄이지 못하게 (끌면 여러 개를 함께 끌 수 있다)
            container.Focus();
        }
    }

    private void OnFilePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_selectOnRelease && _pressedItem is { } item)
        {
            FileList.SelectedItems?.Clear();
            FileList.SelectedItem = item;
        }
        _selectOnRelease = false;
        _dragStart = null;
    }

    /// <summary>마우스 앞으로/뒤로 버튼.</summary>
    private void HandleMouseNavigation(PointerPressedEventArgs e)
    {
        if (_editMode || _vm is null)
            return;
        switch (e.GetCurrentPoint(this).Properties.PointerUpdateKind)
        {
            case PointerUpdateKind.XButton1Pressed:
                _vm.GoBack();
                break;
            case PointerUpdateKind.XButton2Pressed:
                _vm.GoForward();
                break;
        }
    }

    // ================= 키보드 =================

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // 우클릭 메뉴가 열려 있는 동안은 키를 메뉴가 쓴다 (화살표·Enter·Esc·글자)
        if (e.Handled || _editMode || _vm is null || _actions is null || MenuIsOpen)
            return;
        if (e.Source is TextBox box)
        {
            // 이름 입력 상자: Enter와 Esc만. 다른 단축키는 상자가 쓴다.
            if (box.Classes.Contains("fw-rename"))
                OnRenameKeyDown(box, e);
            return;
        }

        var mods = e.KeyModifiers;
        var inList = FileList.IsKeyboardFocusWithin;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left when mods == KeyModifiers.Alt:
            case Key.BrowserBack:
            case Key.Back when mods == KeyModifiers.None:
                _vm.GoBack();
                break;
            case Key.Right when mods == KeyModifiers.Alt:
            case Key.BrowserForward:
                _vm.GoForward();
                break;
            case Key.Up when mods == KeyModifiers.Alt:
                _vm.GoUp();
                break;
            case Key.F5:
            case Key.R when mods == KeyModifiers.Control:
                _vm.Refresh();
                break;
            case Key.N when mods == (KeyModifiers.Control | KeyModifiers.Shift):
                _ = _actions.NewFolderAsync();
                break;
            case Key.Enter when mods == KeyModifiers.Alt:
                _actions.ShowProperties(inList && SelectedItems() is { Count: > 0 } sel
                    ? sel.Select(i => i.Path).ToList()
                    : _vm is { CanUseCurrentFolder: true, CurrentPath: { } p } ? [p] : []);
                break;
            case Key.Enter when inList && mods == KeyModifiers.None:
                _ = _actions.OpenAsync(SelectedItems());
                break;
            case Key.F2 when inList && SelectedItems() is [var only]:
                BeginRename(only);
                break;
            case Key.Delete when inList:
                _ = _actions.DeleteAsync(SelectedItems(), permanently: mods == KeyModifiers.Shift);
                break;
            case Key.C when inList && mods == KeyModifiers.Control:
                _actions.Copy(SelectedItems(), cut: false);
                break;
            case Key.X when inList && mods == KeyModifiers.Control:
                _actions.Copy(SelectedItems(), cut: true);
                break;
            case Key.C when inList && mods == (KeyModifiers.Control | KeyModifiers.Shift):
                _actions.CopyAsPath(SelectedItems().Select(i => i.Path));
                break;
            case Key.V when mods == KeyModifiers.Control:
                _ = _actions.PasteAsync(_vm.CurrentPath);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    // ================= 이름 바꾸기 =================

    /// <summary>이름 바꾸기를 시작한다: 그 줄만 선택하고 이름 칸을 입력 상자로 바꿔 확장자 앞까지 선택한다.</summary>
    private void BeginRename(FileItemViewModel item)
    {
        if (_vm is null || _actions is not { CanAct: true })
            return;
        foreach (var other in _vm.Items.Where(i => i.IsRenaming && !ReferenceEquals(i, item)))
            other.IsRenaming = false;
        _preparedRename = null; // 새 상자는 FocusRenameBox가 채운 뒤에야 확정할 수 있다
        FileList.SelectedItems?.Clear();
        FileList.SelectedItem = item;
        FileList.ScrollIntoView(item);
        item.IsRenaming = true;
        // 입력 상자가 보이고 배치된 뒤에 글자·선택·초점을 준다
        Dispatcher.UIThread.Post(() => FocusRenameBox(item), DispatcherPriority.Input);
    }

    private void FocusRenameBox(FileItemViewModel item)
    {
        if (!item.IsRenaming)
            return;
        if (RenameBoxOf(item) is not { } box)
        {
            EndRename(item); // 그 줄이 그사이 사라졌다: 입력 상자 없이 이름 바꾸기가 열려 있지 않게
            return;
        }
        box.Text = item.Name;
        _preparedRename = (box, item);
        // 파일 탐색기처럼 확장자 앞까지만 선택
        var length = !item.IsFolder && item.Extension.Length > 0 && item.DisplayName.Length > 0
            ? item.Name.Length - item.Extension.Length - 1
            : item.Name.Length;
        Activate();
        box.Focus();
        box.SelectionStart = 0;
        box.SelectionEnd = length;
    }

    private TextBox? RenameBoxOf(FileItemViewModel item) =>
        (FileList.ContainerFromItem(item) as Visual)?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();

    private void OnRenameKeyDown(TextBox box, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = CommitRenameAsync(box, fromEnter: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (box.DataContext is FileItemViewModel item)
                EndRename(item);
        }
    }

    private async void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
            await CommitRenameAsync(box, fromEnter: false);
    }

    /// <summary>다른 창을 눌러 이 창이 비활성화되면 초점을 잃은 것으로 확정한다.</summary>
    internal void CommitRenameOnDeactivated()
    {
        if (_vm?.Items.FirstOrDefault(i => i.IsRenaming) is { } item && RenameBoxOf(item) is { } box)
            _ = CommitRenameAsync(box, fromEnter: false);
    }

    /// <param name="fromEnter">Enter로 확정 (잘못된 이름이면 계속 고치게 한다). 아니면 다른 곳을 눌러 확정 (잘못된 이름이면 취소).</param>
    private async Task CommitRenameAsync(TextBox box, bool fromEnter)
    {
        if (_actions is null || _renameBusy || box.DataContext is not FileItemViewModel { IsRenaming: true } item)
            return;
        if (_preparedRename is not { } prepared || !ReferenceEquals(prepared.Box, box) || !ReferenceEquals(prepared.Item, item))
        {
            EndRename(item); // 이 항목을 위해 채운 상자가 아니다: 글자는 이 항목의 것이 아니므로 취소한다
            return;
        }
        _renameBusy = true;
        try
        {
            var outcome = await _actions.CommitRenameAsync(item, box.Text ?? "", fromEnter);
            if (outcome == RenameOutcome.Finished)
                EndRename(item);
            else
                Dispatcher.UIThread.Post(() =>
                {
                    if (item.IsRenaming)
                        box.Focus();
                }, DispatcherPriority.Input);
        }
        finally
        {
            _renameBusy = false;
        }
    }

    private void EndRename(FileItemViewModel item)
    {
        item.IsRenaming = false;
        if (_preparedRename is { } prepared && ReferenceEquals(prepared.Item, item))
            _preparedRename = null; // 확인을 기다리는 사이 다른 항목의 이름 바꾸기가 시작됐으면 그쪽 기록은 둔다
        FocusItem(item);
    }

    /// <summary>창이 활성화돼 있을 때만 키보드 초점을 옮긴다 (자동 새로 고침이 다른 앱의 초점을 뺏지 않게).</summary>
    private void FocusItem(FileItemViewModel item)
    {
        if (!IsActive)
            return;
        Dispatcher.UIThread.Post(() => (FileList.ContainerFromItem(item) as ListBoxItem)?.Focus(), DispatcherPriority.Loaded);
    }

    private static bool Inside<T>(Visual? source) where T : Visual => source?.FindAncestorOfType<T>(includeSelf: true) is not null;
}
