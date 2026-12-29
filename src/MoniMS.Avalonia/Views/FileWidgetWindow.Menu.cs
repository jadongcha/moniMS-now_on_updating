using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;

namespace MoniMS.Avalonia.Views;

/// <summary>
/// 파일 위젯 창의 우클릭 메뉴 (WPF FileWidgetWindow의 "우클릭 메뉴" 절). 우클릭, 메뉴 키, Shift+F10이 모두 ContextRequested로 온다.
/// 항목은 FileMenuBuilder가 정하고, 이 파일은 그것을 MenuItem으로 바꿔 띄우는 일(FileMenuEntry → MenuItem은 여기 한 곳)과
/// Shift를 누른 채 열었을 때의 OS 메뉴를 맡는다. 메뉴는 열 때마다 새로 만든다 (언어와 클립보드 상태가 최신이 되도록).
/// </summary>
public partial class FileWidgetWindow
{
    /// <summary>지금(또는 방금까지) 열려 있는 우클릭 메뉴. 열려 있는 동안은 창의 단축키를 막는다.</summary>
    private ContextMenu? _openMenu;

    /// <summary>테스트용: 열려 있는 우클릭 메뉴. 없으면 null.</summary>
    internal ContextMenu? CurrentMenu => _openMenu is { IsOpen: true } ? _openMenu : null;

    private bool MenuIsOpen => _openMenu is { IsOpen: true };

    private void InitMenu()
    {
        FileList.ContextRequested += OnFileContextRequested;
        SidebarList.ContextRequested += OnSidebarContextRequested;
    }

    private bool ShiftHeld => _modifiers.HasFlag(KeyModifiers.Shift);

    // ================= 열기 =================

    private void OnFileContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_vm is null || _actions is null || Inside<TextBox>(e.Source as Visual))
            return; // 이름 입력 상자는 자기 메뉴(잘라내기·붙여넣기)
        e.Handled = true;
        if (_editMode)
            return;

        var keyboard = !e.TryGetPosition(this, out var position);
        var container = keyboard ? FocusedRow(FileList) : RowOf(e.Source as Visual);
        var shift = ShiftHeld;
        var screen = keyboard ? AnchorBelow((Control?)container ?? FileList) : this.PointToScreen(position);
        var builder = new FileMenuBuilder(_vm, _actions);

        if (container?.DataContext is FileItemViewModel item)
        {
            if (!container.IsSelected)
            {
                FileList.SelectedItems?.Clear();
                FileList.SelectedItem = item;
            }
            var items = SelectedItems();
            if (shift)
                PostItemsMenu(items, screen, extended: true);
            else
                OpenMenu(builder.ForItems(items, BeginRename, () => PostItemsMenu(items, screen, ShiftHeld)), keyboard ? container : FileList, keyboard);
        }
        else
        {
            FileList.UnselectAll();
            if (shift)
                PostFolderMenu(screen, extended: true);
            else
                OpenMenu(builder.ForBackground(() => _ = _actions.NewFolderAsync(), () => PostFolderMenu(screen, ShiftHeld)), FileList, keyboard);
        }
    }

    private void OnSidebarContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_vm is null || _actions is null)
            return;
        e.Handled = true;
        if (_editMode)
            return;

        var keyboard = !e.TryGetPosition(this, out _);
        var container = keyboard ? FocusedRow(SidebarList) : RowOf(e.Source as Visual);
        var builder = new FileMenuBuilder(_vm, _actions);
        var entries = container?.DataContext is SidebarFolderViewModel folder
            ? builder.ForSidebar(folder)
            : builder.ForSidebarBackground();
        OpenMenu(entries, keyboard ? (Control?)container ?? SidebarList : SidebarList, keyboard);
    }

    /// <summary>키보드 초점이 있는 줄 (메뉴 키·Shift+F10으로 열 때).</summary>
    private ListBoxItem? FocusedRow(ListBox list) =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused &&
        focused.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } row && list.IsVisualAncestorOf(row)
            ? row
            : null;

    private static ListBoxItem? RowOf(Visual? source) => source?.FindAncestorOfType<ListBoxItem>(includeSelf: true);

    /// <summary>OS 메뉴를 띄울 화면 위치(픽셀): 키보드로 열었으면 그 줄 아래.</summary>
    private static PixelPoint AnchorBelow(Control anchor) =>
        anchor.PointToScreen(new Point(24, Math.Min(anchor.Bounds.Height, 26)));

    private void OpenMenu(IReadOnlyList<FileMenuEntry> entries, Control target, bool keyboard)
    {
        if (entries.Count == 0)
            return;
        var menu = BuildMenu(entries);
        if (keyboard)
        {
            // 포인터가 없으니 줄 아래에 붙인다
            menu.Placement = PlacementMode.Bottom;
            menu.HorizontalOffset = 24;
        }
        TrackModifiers(menu);
        _openMenu = menu;
        menu.Open(target);
    }

    /// <summary>
    /// 메뉴는 창이 아닌 자기 팝업에 떠서 창의 수정 키 처리기가 메뉴 안의 키·포인터를 보지 못한다.
    /// 메뉴가 열린 뒤 누르거나 뗀 Shift도 "Show more options"가 읽도록 메뉴에서도 기억한다.
    /// </summary>
    private void TrackModifiers(ContextMenu menu)
    {
        menu.AddHandler(PointerPressedEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        menu.AddHandler(PointerReleasedEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        menu.AddHandler(KeyDownEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
        menu.AddHandler(KeyUpEvent, (_, e) => _modifiers = e.KeyModifiers, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // ================= FileMenuEntry → MenuItem =================

    private ContextMenu BuildMenu(IReadOnlyList<FileMenuEntry> entries)
    {
        var menu = new ContextMenu();
        menu.Classes.Add("fw-menu");
        foreach (var entry in entries)
            menu.Items.Add(BuildItem(entry));
        return menu;
    }

    private Control BuildItem(FileMenuEntry entry)
    {
        if (entry.IsSeparator)
        {
            var separator = new Separator();
            separator.Classes.Add("fw-sep");
            return separator;
        }
        var item = new MenuItem { Header = entry.Text, IsEnabled = entry.Enabled };
        item.Classes.Add("fw-item");
        if (entry.Glyph.Length > 0)
            item.Icon = new TextBlock { Text = entry.Glyph, FontFamily = (FontFamily)this.FindResource("FwIconFont")!, FontSize = 13 };
        if (entry.Gesture is { } gesture)
            item.InputGesture = KeyGesture.Parse(gesture); // 표시만 한다 (단축키는 창이 받는다)
        if (entry.Bold)
            item.FontWeight = FontWeight.SemiBold;
        if (entry.Checked == true)
            item.Classes.Add("fw-checked");
        if (entry.Children is { } children)
        {
            item.Classes.Add("fw-sub");
            foreach (var child in children)
                item.Items.Add(BuildItem(child));
        }
        else if (entry.Run is { } run)
        {
            item.Click += (_, _) => _actions?.Run(run);
        }
        return item;
    }

    // ================= OS의 원래 메뉴 =================

    /// <summary>Avalonia 메뉴가 완전히 닫힌 뒤에 연다. 위치는 화면 픽셀.</summary>
    private void PostItemsMenu(IReadOnlyList<FileItemViewModel> items, PixelPoint at, bool extended) =>
        Dispatcher.UIThread.Post(() => _actions?.ShowItemsMenu(items, at.X, at.Y, extended, verb => HandleOsVerb(items, verb)),
            DispatcherPriority.Input);

    private void PostFolderMenu(PixelPoint at, bool extended) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_vm is { CanUseCurrentFolder: true, CurrentPath: { } folder })
                _actions?.ShowFolderMenu(folder, at.X, at.Y, extended);
        }, DispatcherPriority.Input);

    /// <summary>OS 메뉴의 "이름 바꾸기"는 위젯 안의 이름 바꾸기로 돌린다.</summary>
    private bool HandleOsVerb(IReadOnlyList<FileItemViewModel> items, string verb)
    {
        if (!string.Equals(verb, "rename", StringComparison.OrdinalIgnoreCase))
            return false;
        if (items is [var only])
            BeginRename(only);
        return true;
    }
}
