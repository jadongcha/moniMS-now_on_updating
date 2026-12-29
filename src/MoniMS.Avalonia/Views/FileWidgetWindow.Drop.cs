using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;

namespace MoniMS.Avalonia.Views;

/// <summary>파일 위젯 창의 끌어 놓기 (WPF FileWidgetWindow의 해당 절을 옮긴 것): 받는 쪽과 끌기 시작.</summary>
public partial class FileWidgetWindow
{
    /// <summary>끌기를 시작하는 거리 (가로·세로 각각, DIP). WPF 기본값.</summary>
    internal const double DragThreshold = 4;

    /// <summary>지금 놓을 곳으로 강조된 줄 (파일 줄 또는 왼쪽 폴더 줄).</summary>
    private object? _dropHighlight;

    /// <summary>누른 자리(목록 좌표)와 그때의 인자. 임계값을 넘으면 끌기를 시작하고 비운다.</summary>
    private (Point Start, PointerPressedEventArgs Press)? _dragStart;

    /// <summary>실제 끌기 호출. 테스트가 바꿔 끌기가 시작됐는지만 본다.</summary>
    internal Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> DragRunner { get; set; } =
        DragDrop.DoDragDropAsync;

    private void InitDrop()
    {
        foreach (var list in new[] { SidebarList, FileList })
        {
            // 자식 요소 위로 넘어갈 때도 들어오기가 오므로 같은 처리기로 강조를 유지한다 (안 하면 깜박인다)
            list.AddHandler(DragDrop.DragEnterEvent, OnDragOver);
            list.AddHandler(DragDrop.DragOverEvent, OnDragOver);
            list.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
            list.AddHandler(DragDrop.DropEvent, OnDrop);
        }
        FileList.AddHandler(PointerMovedEvent, OnFilePointerMoved, global::Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // ================= 받는 쪽 =================

    /// <summary>보내는 쪽이 허락한 동작 안에서 복사·이동을 정한다 (WPF DropAction 규칙).</summary>
    internal static TransferAction RestrictToAllowed(TransferAction action, DragDropEffects allowed)
    {
        if (action == TransferAction.Move && !allowed.HasFlag(DragDropEffects.Move))
            action = allowed.HasFlag(DragDropEffects.Copy) ? TransferAction.Copy : TransferAction.None;
        if (action == TransferAction.Copy && !allowed.HasFlag(DragDropEffects.Copy))
            action = TransferAction.None;
        return action;
    }

    /// <summary>모든 항목에 로컬 경로가 있으면 그 경로들, 하나라도 없으면 null.</summary>
    internal static IReadOnlyList<string>? LocalPaths(IEnumerable<IStorageItem>? items) =>
        items is null ? null : LocalPaths(items.Select(i => i.TryGetLocalPath()));

    /// <summary>경로 목록 쪽: 비었거나 경로가 없는(null·빈) 항목이 하나라도 있으면 null.</summary>
    internal static IReadOnlyList<string>? LocalPaths(IEnumerable<string?> paths)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            result.Add(path);
        }
        return result.Count > 0 ? result : null;
    }

    private static IReadOnlyList<string>? PathsOf(IDataTransfer data) => LocalPaths(data.TryGetFiles());

    /// <summary>놓을 폴더: 폴더 줄 위면 그 폴더, 왼쪽 목록이면 있는 폴더, 아니면 쓸 수 있을 때 지금 폴더.</summary>
    private (string Folder, object? Highlight)? DropTargetAt(ListBox list, DragEventArgs e)
    {
        // 스크롤바는 줄 위에 겹쳐 뜬다: 스크롤바 위면 그 아래 줄을 놓을 곳으로 보지 않는다
        var row = list.GetVisualsAt(e.GetPosition(list))
            .TakeWhile(v => v.FindAncestorOfType<ScrollBar>(includeSelf: true) is null)
            .Select(v => v.FindAncestorOfType<ListBoxItem>(includeSelf: true))
            .FirstOrDefault(r => r is not null);
        if (ReferenceEquals(list, SidebarList))
            return row?.DataContext is SidebarFolderViewModel { Exists: true } folder ? (folder.Path, folder) : null;
        if (row?.DataContext is FileItemViewModel { IsFolder: true } target)
            return (target.Path, target);
        return _vm is { CanUseCurrentFolder: true, CurrentPath: { } current } ? (current, null) : null;
    }

    private TransferAction DropAction(object? sender, DragEventArgs e, out (string Folder, object? Highlight)? target,
        out IReadOnlyList<string>? paths)
    {
        target = null;
        paths = null;
        if (_editMode || _actions is not { CanAct: true } || sender is not ListBox list || PathsOf(e.DataTransfer) is not { } found)
            return TransferAction.None;
        paths = found;
        target = DropTargetAt(list, e);
        if (target is not { } t)
            return TransferAction.None;
        var action = FileTransferRules.ForDrop(found, t.Folder,
            e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        return RestrictToAllowed(action, e.DragEffects);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var action = DropAction(sender, e, out var target, out _);
        SetDropHighlight(action == TransferAction.None ? null : target?.Highlight);
        e.DragEffects = action switch
        {
            TransferAction.Copy => DragDropEffects.Copy,
            TransferAction.Move => DragDropEffects.Move,
            _ => DragDropEffects.None,
        };
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => SetDropHighlight(null);

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var action = DropAction(sender, e, out var target, out var paths);
        SetDropHighlight(null);
        e.Handled = true;
        if (action == TransferAction.None || target is not { } t || paths is null || _actions is null)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }
        // 복사·이동은 이쪽이 한다. 보내는 쪽이 원본을 따로 지우지 않도록 "복사"로 알린다.
        e.DragEffects = DragDropEffects.Copy;
        _ = _actions.TransferAsync(paths, t.Folder, action); // 실패는 FileWidgetActions가 상태 표시줄로 보낸다
    }

    private void SetDropHighlight(object? target)
    {
        if (ReferenceEquals(target, _dropHighlight))
            return;
        SetDropTarget(_dropHighlight, false);
        SetDropTarget(target, true);
        _dropHighlight = target;
    }

    private static void SetDropTarget(object? item, bool value)
    {
        if (item is FileItemViewModel file)
            file.IsDropTarget = value;
        else if (item is SidebarFolderViewModel folder)
            folder.IsDropTarget = value;
    }

    // ================= 끌기 시작 =================

    private void OnFilePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } drag || _pressedItem is not { } pressed)
            return;
        // 버튼을 놓았는데 놓음 알림을 못 받은 경우(줄이 사라진 채 목록 밖에서 놓음 등)를 끝낸다
        if (!e.GetCurrentPoint(FileList).Properties.IsLeftButtonPressed)
        {
            _dragStart = null;
            return;
        }
        var delta = e.GetPosition(FileList) - drag.Start;
        if (Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold)
            return;
        _dragStart = null;
        _selectOnRelease = false; // 끌기가 시작되면 놓을 때의 선택 바꾸기는 하지 않는다
        var items = FileList.SelectedItems?.Contains(pressed) == true ? SelectedItems() : [pressed];
        _ = StartDragAsync(drag.Press, items);
    }

    /// <summary>다른 앱(파일 탐색기, 메신저, 브라우저 …)에 끌어 놓을 수 있다. 이동은 받는 쪽이 한다.</summary>
    private async Task StartDragAsync(PointerPressedEventArgs press, IReadOnlyList<FileItemViewModel> items)
    {
        try
        {
            var data = new DataTransfer();
            var storage = StorageProvider;
            foreach (var item in items)
            {
                IStorageItem? file = item.IsFolder
                    ? await storage.TryGetFolderFromPathAsync(item.Path)
                    : await storage.TryGetFileFromPathAsync(item.Path);
                if (file is not null)
                    data.Add(DataTransferItem.CreateFile(file));
            }
            if (data.Items.Count > 0)
                await DragRunner(press, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // 끌기를 시작하지 못했다: 조용히 넘기지 않고 상태 표시줄로 알린다
            _vm?.ShowError(ex.Message);
        }
        finally
        {
            SetDropHighlight(null);
        }
    }
}
