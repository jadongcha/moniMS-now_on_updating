using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Files;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Views;

/// <summary>
/// 파일 위젯 창 (WPF FileWidgetWindow를 옮긴 것): 파일 탐색기의 "자세히" 보기를 줄인 모양. 이 클래스는 보기(모양·목록·편집 모드)까지다.
/// 마우스·키보드·이름 바꾸기는 FileWidgetWindow.Input.cs, 우클릭 메뉴는 FileWidgetWindow.Menu.cs, 끌어 놓기는 FileWidgetWindow.Drop.cs.
/// 편집 모드에서는 안을 끌면 이동, 가장자리를 끌면 크기 조절 (사진 위젯과 같은 방식, 비율은 자유).
/// 위치·크기·OS 창 기능은 FileWidgetController가 정한다.
/// </summary>
// _drag는 창이 닫힐 때(Closed) 해제한다. 창 자체는 IDisposable이 아니다.
#pragma warning disable CA1001
public partial class FileWidgetWindow : Window
#pragma warning restore CA1001
{
    /// <summary>표시할 내용. 디자이너/런타임 로더용 기본 생성자에서는 null.</summary>
    private readonly FileWidgetViewModel? _vm;

    private readonly FileWidgetActions? _actions;

    /// <summary>편집 모드의 이동·크기 조절 (비율은 자유, 최소 크기만 지킨다).</summary>
    private readonly WidgetEditDrag _drag;

    private bool _editMode;
    private (WidgetStyle, Color, double)? _appliedStyle;

    /// <summary>왼쪽 목록에서 마우스 버튼을 누르고 있는 동안 (선택이 바뀌어도 키보드 이동으로 보지 않는다).</summary>
    private bool _sidebarPressed;

    /// <summary>열 경계를 누른 때의 포인터 X(창 좌표)와 확장자 열 너비. 끄는 중이 아니면 null.</summary>
    private (double X, double Width)? _gripStart;

    public FileWidgetWindow()
    {
        InitializeComponent();
        _drag = new WidgetEditDrag(this, (start, edge, dx, dy, scale) =>
            WidgetResize.FreeRect(start, edge, dx, dy,
                (int)Math.Ceiling(FileWidgetLayout.MinWidth * scale), (int)Math.Ceiling(FileWidgetLayout.MinHeight * scale)));
        _drag.Changed += (_, _) => MovedOrResized?.Invoke(this, EventArgs.Empty);
        Closed += (_, _) => _drag.Dispose();

        FileList.SelectionChanged += (_, _) => UpdateSelectedCount();
        FileList.SizeChanged += (_, e) =>
        {
            if (_vm is not null)
                _vm.ListWidth = e.NewSize.Width;
        };
        // 왼쪽 목록: 누름·놓음은 목록이 처리하기 전에 알아야 하므로 터널링으로 듣는다
        SidebarList.AddHandler(PointerPressedEvent, (_, _) => _sidebarPressed = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        SidebarList.AddHandler(PointerReleasedEvent, OnSidebarPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        SidebarList.AddHandler(PointerCaptureLostEvent, (_, _) => _sidebarPressed = false, RoutingStrategies.Tunnel, handledEventsToo: true);
        // 목록 밖으로 끌어 놓아도 누름 상태가 남지 않게 창에서도 듣는다
        AddHandler(PointerReleasedEvent, (_, _) =>
        {
            _sidebarPressed = false;
            _gripStart = null; // 열 경계를 놓았는데 완료 알림이 없었던 경우도 끝낸다
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        SidebarList.SelectionChanged += OnSidebarSelectionChanged;
        InitInput();
        // 열 너비는 Thumb가 알려 주는 벡터 대신 창 좌표의 포인터 위치로 정한다
        // (열이 넓어지면 손잡이가 왼쪽으로 옮겨 가서 손잡이 기준 좌표가 움직인다)
        ColumnGrip.AddHandler(PointerPressedEvent, OnColumnGripPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        ColumnGrip.AddHandler(PointerMovedEvent, OnColumnGripMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        ColumnGrip.DragCompleted += OnColumnGripDone;
        // 주소가 길면 지금 폴더 쪽(오른쪽 끝)이 보이게
        CrumbScroller.ScrollChanged += (_, e) =>
        {
            if (e.ExtentDelta.X != 0 || e.ViewportDelta.X != 0)
                CrumbScroller.Offset = new Vector(Math.Max(0, CrumbScroller.Extent.Width - CrumbScroller.Viewport.Width), 0);
        };
    }

    public FileWidgetWindow(FileWidgetViewModel vm, FileWidgetActions actions) : this()
    {
        _vm = vm;
        _actions = actions;
        DataContext = vm;
        // 파일 동작을 지원하지 않는 플랫폼에서는 받지 않는다
        DragDrop.SetAllowDrop(FileList, actions.CanAct);
        DragDrop.SetAllowDrop(SidebarList, actions.CanAct);
        vm.ItemsLoaded += OnItemsLoaded;
        Closed += (_, _) => vm.ItemsLoaded -= OnItemsLoaded;
    }

    /// <summary>편집 모드에서 창이 옮겨졌거나(끄는 동안 여러 번) 크기 조절을 마쳤을 때.</summary>
    public event EventHandler? MovedOrResized;

    // ================= 모양 =================

    /// <param name="backgroundOpacity">배경만의 불투명도. 글자·아이콘은 그대로.</param>
    public void ApplyStyle(WidgetStyle style, Color accent, double backgroundOpacity)
    {
        // 강조색 변경 알림은 자주 오는데 대부분 위젯과 상관없다. 같으면 다시 그리지 않는다.
        if (_appliedStyle == (style, accent, backgroundOpacity))
            return;
        _appliedStyle = (style, accent, backgroundOpacity);
        var light = style == WidgetStyle.Light;
        // 배경/테두리는 "불투명도 100%일 때"의 색. 유리 스타일은 100%여도 반투명.
        var (bg, border, text, subtle, divider, hover, input) = style switch
        {
            WidgetStyle.Light => ("#FFF9FAFB", "#1F000000", "#FF1A1A1A", "#FF5F6672", "#14000000", "#0C000000", "#0A000000"),
            WidgetStyle.Glass => ("#66000000", "#40FFFFFF", "#FFFFFFFF", "#FFD6DCE5", "#26FFFFFF", "#1AFFFFFF", "#1AFFFFFF"),
            _ => ("#FF1F2023", "#33FFFFFF", "#FFF3F4F6", "#FF9AA1AC", "#1AFFFFFF", "#12FFFFFF", "#12FFFFFF"),
        };
        var opacity = Math.Clamp(backgroundOpacity, 0, 1);

        // 완전히 투명한 픽셀은 클릭이 바탕화면으로 빠져나가므로 아주 조금은 남긴다 (눈에는 안 보임)
        WidgetBrushes.Set(this, "FwBackground", WidgetBrushes.CardBackground(bg, opacity));
        WidgetBrushes.Set(this, "FwBorder", WidgetBrushes.CardBorder(border, opacity));
        WidgetBrushes.Set(this, "FwText", Color.Parse(text));
        WidgetBrushes.Set(this, "FwSubtle", Color.Parse(subtle));
        WidgetBrushes.Set(this, "FwDivider", Color.Parse(divider));
        WidgetBrushes.Set(this, "FwHover", Color.Parse(hover));
        WidgetBrushes.Set(this, "FwInput", Color.Parse(input));
        WidgetBrushes.Set(this, "FwSelected", Color.FromArgb(light ? (byte)0x38 : (byte)0x55, accent.R, accent.G, accent.B));
        WidgetBrushes.Set(this, "FwSelectedHover", Color.FromArgb(light ? (byte)0x4C : (byte)0x70, accent.R, accent.G, accent.B));
        WidgetBrushes.Set(this, "FwAccent", accent);
        WidgetBrushes.Set(this, "FwError", light ? Color.Parse("#FFC42B1C") : Color.Parse("#FFFF99A4"));
        // 메뉴·이름 입력 상자는 배경이 비치면 읽기 어려우므로 항상 불투명
        WidgetBrushes.Set(this, "FwMenuBackground", light ? Color.Parse("#FFF9F9F9") : Color.Parse("#FF2B2B2B"));
        WidgetBrushes.Set(this, "FwMenuBorder", light ? Color.Parse("#FFE0E0E0") : Color.Parse("#FF3D3D3D"));
        WidgetBrushes.Set(this, "FwMenuHover", light ? Color.Parse("#0F000000") : Color.Parse("#14FFFFFF"));
        // 앱 공용 스크롤바 색
        WidgetBrushes.Set(this, "StrongStrokeBrush", light ? Color.Parse("#40000000") : Color.Parse("#50FFFFFF"));
        WidgetBrushes.Set(this, "SubtleTextBrush", Color.Parse(subtle));
        WidgetBrushes.Set(this, "AccentBrush", accent);
    }

    public void SetEditMode(bool enabled)
    {
        _drag.IsEditMode = enabled; // 끄면 진행 중인 크기 조절도 끝낸다
        _editMode = enabled;
        EditOverlay.IsVisible = enabled;
    }

    // ================= 목록 =================

    /// <summary>선택한 항목 (목록 순서).</summary>
    internal IReadOnlyList<FileItemViewModel> SelectedItems()
    {
        if (_vm is null || FileList.SelectedItems is not { } selectedItems)
            return [];
        var selected = new HashSet<object>(selectedItems.Cast<object>());
        return _vm.Items.Where(selected.Contains).ToList();
    }

    private void UpdateSelectedCount()
    {
        if (_vm is not null)
            _vm.SelectedCount = FileList.SelectedItems?.Count ?? 0;
    }

    /// <summary>폴더를 다시 읽은 뒤: 고를 항목을 고르고 보이게 한다. 새 폴더면 이름 바꾸기를 시작하고, 아니면 키보드 초점을 준다.</summary>
    private void OnItemsLoaded(object? sender, ItemsLoadedEventArgs e)
    {
        if (_vm is null)
            return;
        if (e.Select.Count > 0)
        {
            var wanted = new HashSet<string>(e.Select, StringComparer.OrdinalIgnoreCase);
            FileList.SelectedItems?.Clear();
            FileItemViewModel? first = null;
            foreach (var item in _vm.Items.Where(i => wanted.Contains(i.Path)))
            {
                FileList.SelectedItems?.Add(item);
                first ??= item;
            }
            if (first is not null)
            {
                FileList.ScrollIntoView(first);
                if (e.Rename)
                    BeginRename(first);
                else
                    FocusItem(first);
            }
        }
        else if (!e.SameFolder)
        {
            // 다른 폴더: 맨 위부터
            if (_vm.Items.Count > 0)
                FileList.ScrollIntoView(_vm.Items[0]);
        }
        UpdateSelectedCount();
    }

    /// <summary>왼쪽 목록의 줄을 누르면 그 폴더로 (놓을 때). 편집 모드에서는 덮개가 막는다.</summary>
    private void OnSidebarPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _sidebarPressed = false;
        if (_editMode || _vm is null || e.InitialPressMouseButton != MouseButton.Left)
            return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: SidebarFolderViewModel folder })
            return;
        if (!FileTransferRules.PathsEqual(folder.Path, _vm.CurrentPath))
            _vm.Navigate(folder.Path);
    }

    /// <summary>키보드(화살표)로 왼쪽 목록을 옮겨 다닐 때.</summary>
    private void OnSidebarSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_vm is not null && SidebarList.IsKeyboardFocusWithin && !_sidebarPressed &&
            SidebarList.SelectedItem is SidebarFolderViewModel folder && !ReferenceEquals(folder, _vm.CurrentRoot))
            _vm.Navigate(folder.Path);
    }

    private void OnCrumbClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: BreadcrumbViewModel crumb })
            _vm?.Navigate(crumb.Path);
    }

    /// <summary>폴더 추가. 실패는 FileWidgetActions가 상태 표시줄로 보내므로 던지지 않는다.</summary>
    private async void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        if (_actions is not null)
            await _actions.AddFoldersAsync();
    }

    private void OnColumnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        _gripStart = (e.GetPosition(this).X, _vm.ExtensionColumn);
    }

    /// <summary>누른 곳에서 왼쪽으로 움직인 만큼 확장자 열이 넓어진다.</summary>
    private void OnColumnGripMoved(object? sender, PointerEventArgs e)
    {
        if (_gripStart is not { } start || _vm is null)
            return;
        _vm.ResizeExtensionColumn(start.Width - (e.GetPosition(this).X - start.X));
    }

    private void OnColumnGripDone(object? sender, VectorEventArgs e)
    {
        _gripStart = null;
        _vm?.CommitColumnWidth();
    }

    // ---------------- 이동·크기 조절 (편집 모드) ----------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _drag.OnPressed(e);
        HandleMouseNavigation(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _drag.OnMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag.OnReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag.OnCaptureLost();
    }
}
