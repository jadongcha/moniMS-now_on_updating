using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

/// <summary>파일 위젯 창의 끌어 놓기. 화면 없는 창에 가짜 셸을 붙이고, 파일과 설정은 임시 폴더에 둔다.</summary>
public sealed class FileWidgetDropTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fwd-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileShell _shell = new();
    private readonly SettingsStore _settings;
    private readonly List<FileWidgetController> _controllers = [];

    public FileWidgetDropTests()
    {
        Directory.CreateDirectory(_dir);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
    }

    public void Dispose()
    {
        foreach (var c in _controllers)
            c.Dispose();
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([_dir, "files", .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    private string File_(string name, params string[] folder)
    {
        var path = Path.Combine(Folder(folder), name);
        File.WriteAllText(path, "x");
        return path;
    }

    private async Task<FileWidgetWindow> Ready(string[]? folders = null, bool canAct = true)
    {
        var l = _settings.Current.FileWidget;
        l.Visible = true;
        l.Folders = folders is null ? [Folder()] : [.. folders];
        l.Left = 100;
        l.Top = 50;
        var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), _shell, NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance);
        var c = new FileWidgetController(_settings, new FakeTheme(), vm, _shell, new FakeDialogs(), new FakeCapabilities(canAct),
            new FakeWidgetPlatform(), NullLogger<FileWidgetController>.Instance)
        {
            ScreensOverride = () => [new ScreenArea(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1040), 1, true)],
            RecreateDelay = TimeSpan.FromMilliseconds(1),
        };
        _controllers.Add(c);
        c.Initialize();
        var window = c.CurrentWindow!;
        if (vm.PendingLoad is { } load)
            await load;
        Pump(window);
        return window;
    }

    private static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static FileWidgetViewModel VmOf(FileWidgetWindow window) => (FileWidgetViewModel)window.DataContext!;

    private static ListBox ListOf(Window window) => window.FindControl<ListBox>("FileList")!;

    private static ListBox SidebarOf(Window window) => window.FindControl<ListBox>("SidebarList")!;

    private static List<ListBoxItem> Rows(ListBox list) => [.. list.GetVisualDescendants().OfType<ListBoxItem>()];

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static Point EmptySpace(ListBox list, Window window) =>
        list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height - 8), window)!.Value;

    /// <summary>진짜 IStorageItem으로 만든 끌어 온 데이터. 헤드리스 저장소가 경로로 항목을 만들어 준다.</summary>
    private static async Task<DataTransfer> DataOf(Window window, params string[] paths)
    {
        var data = new DataTransfer();
        foreach (var path in paths)
        {
            IStorageItem? item = Directory.Exists(path)
                ? await window.StorageProvider.TryGetFolderFromPathAsync(path)
                : await window.StorageProvider.TryGetFileFromPathAsync(path);
            Assert.NotNull(item);
            data.Add(DataTransferItem.CreateFile(item!));
        }
        return data;
    }

    private static void Hover(Window window, Point point, IDataTransfer data, DragDropEffects effects = DragDropEffects.Copy | DragDropEffects.Move,
        RawInputModifiers mods = RawInputModifiers.None)
    {
        // 실제 끌기처럼 들어온 뒤에 움직인다
        window.DragDrop(point, RawDragEventType.DragEnter, data, effects, mods);
        window.DragDrop(point, RawDragEventType.DragOver, data, effects, mods);
    }

    private static void Drop(Window window, Point point, IDataTransfer data, DragDropEffects effects = DragDropEffects.Copy | DragDropEffects.Move,
        RawInputModifiers mods = RawInputModifiers.None) =>
        window.DragDrop(point, RawDragEventType.Drop, data, effects, mods);

    private List<string> Transfers() => [.. _shell.Calls.Where(c => c.StartsWith("Transfer", StringComparison.Ordinal))];

    [Theory] // (규칙 동작, 허용, 결과)
    [InlineData(TransferAction.Move, DragDropEffects.Copy, TransferAction.Copy)]
    [InlineData(TransferAction.Move, DragDropEffects.Link, TransferAction.None)]
    [InlineData(TransferAction.Copy, DragDropEffects.Move, TransferAction.None)]
    [InlineData(TransferAction.Move, DragDropEffects.Move, TransferAction.Move)]
    public void Allowed_effects_limit_the_action(TransferAction action, DragDropEffects allowed, TransferAction expected) =>
        Assert.Equal(expected, FileWidgetWindow.RestrictToAllowed(action, allowed));

    [AvaloniaFact]
    public async Task Items_without_a_local_path_are_refused()
    {
        var file = File_("a.txt");
        var window = await Ready();
        var item = (await window.StorageProvider.TryGetFileFromPathAsync(file))!;

        Assert.Equal([file], FileWidgetWindow.LocalPaths([item]));
        // IStorageItem은 직접 구현할 수 없어서 경로가 없는 항목은 경로 목록 쪽 오버로드로 확인한다
        Assert.Null(FileWidgetWindow.LocalPaths([file, null]));
        Assert.Null(FileWidgetWindow.LocalPaths((IEnumerable<IStorageItem>?)null));
        Assert.Null(FileWidgetWindow.LocalPaths(Array.Empty<IStorageItem>()));
    }

    [AvaloniaFact]
    public async Task Drop_on_a_folder_row_targets_that_folder()
    {
        var src = File_("a.txt", "elsewhere");
        var sub = Folder("sub");
        var window = await Ready();
        var folderRow = Rows(ListOf(window)).Single(r => ((FileItemViewModel)r.DataContext!).IsFolder && ((FileItemViewModel)r.DataContext!).Path == sub);
        var point = CenterOf(folderRow, window);
        var data = await DataOf(window, src);

        Hover(window, point, data);
        Assert.True(((FileItemViewModel)folderRow.DataContext!).IsDropTarget);
        Drop(window, point, data);

        Assert.Equal([$"Transfer Move {src} -> {sub}"], Transfers());
        Assert.False(((FileItemViewModel)folderRow.DataContext!).IsDropTarget);
    }

    [AvaloniaFact]
    public async Task Drop_on_empty_space_targets_the_current_folder()
    {
        var src = File_("a.txt", "elsewhere");
        var here = Folder();
        File_("b.txt");
        var window = await Ready();
        var data = await DataOf(window, src);
        var point = EmptySpace(ListOf(window), window);

        Hover(window, point, data);
        Drop(window, point, data);

        Assert.Equal([$"Transfer Move {src} -> {here}"], Transfers());
    }

    [AvaloniaFact]
    public async Task Drop_on_a_missing_sidebar_folder_is_refused()
    {
        var src = File_("a.txt", "elsewhere");
        var missing = Path.Combine(_dir, "gone");
        var window = await Ready([Folder(), missing]);
        var row = Rows(SidebarOf(window)).Single(r => r.DataContext is SidebarFolderViewModel { Exists: false });
        var data = await DataOf(window, src);

        Hover(window, CenterOf(row, window), data);
        Drop(window, CenterOf(row, window), data);

        Assert.Empty(Transfers());
        Assert.False(((SidebarFolderViewModel)row.DataContext!).IsDropTarget);
    }

    [AvaloniaFact]
    public async Task Drop_on_an_existing_sidebar_folder_targets_it()
    {
        var src = File_("a.txt", "elsewhere");
        var other = Folder("other");
        var window = await Ready([Folder(), other]);
        var row = Rows(SidebarOf(window)).Single(r => r.DataContext is SidebarFolderViewModel f && f.Path == other);
        var data = await DataOf(window, src);

        Hover(window, CenterOf(row, window), data);
        Drop(window, CenterOf(row, window), data);

        Assert.Equal([$"Transfer Move {src} -> {other}"], Transfers());
    }

    [AvaloniaFact]
    public async Task Drop_on_an_unreadable_folder_is_refused()
    {
        var src = File_("a.txt", "elsewhere");
        var window = await Ready([Path.Combine(_dir, "gone")]);
        Assert.NotNull(VmOf(window).Message);
        var data = await DataOf(window, src);
        var point = EmptySpace(ListOf(window), window);

        Hover(window, point, data);
        Drop(window, point, data);

        Assert.Empty(Transfers());
    }

    [AvaloniaFact]
    public async Task Drop_into_an_empty_folder_targets_it()
    {
        var src = File_("a.txt", "elsewhere");
        var empty = Folder("empty");
        var window = await Ready([empty]);
        Assert.Equal(Localizer.Instance["File.Message.Empty"], VmOf(window).Message);
        var data = await DataOf(window, src);
        var point = EmptySpace(ListOf(window), window);

        Hover(window, point, data);
        Drop(window, point, data);

        Assert.Equal([$"Transfer Move {src} -> {empty}"], Transfers());
    }

    [AvaloniaFact]
    public async Task Drop_over_the_scrollbar_targets_the_current_folder()
    {
        var src = File_("a.txt", "elsewhere");
        var here = Folder();
        var sub = Folder("sub");
        for (var i = 0; i < 60; i++)
            File_($"f{i:00}.txt");
        var window = await Ready();
        var list = ListOf(window);
        var bar = list.GetVisualDescendants().OfType<ScrollBar>().Single();
        var row = Rows(list).Single(r => ((FileItemViewModel)r.DataContext!).Path == sub);
        var point = new Point(CenterOf(bar, window).X, CenterOf(row, window).Y);
        var data = await DataOf(window, src);

        Hover(window, point, data);
        // 전제: 그 자리에 스크롤바와 폴더 줄이 겹쳐 있다 (히트 테스트는 렌더 뒤의 트리를 보므로 Hover 다음에 확인한다)
        var visuals = list.GetVisualsAt(window.TranslatePoint(point, list)!.Value).ToList();
        Assert.Contains(visuals, v => v.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null);
        Assert.Contains(visuals, v => ReferenceEquals(v.FindAncestorOfType<ListBoxItem>(includeSelf: true), row));
        Assert.False(((FileItemViewModel)row.DataContext!).IsDropTarget);
        Drop(window, point, data);

        Assert.Equal([$"Transfer Move {src} -> {here}"], Transfers());
    }

    [AvaloniaFact]
    public async Task Hovering_highlights_only_one_target()
    {
        var src = File_("a.txt", "elsewhere");
        Folder("sub1");
        Folder("sub2");
        var window = await Ready();
        var folders = Rows(ListOf(window)).Where(r => ((FileItemViewModel)r.DataContext!).IsFolder && ((FileItemViewModel)r.DataContext!).Name.StartsWith("sub", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, folders.Count);
        var data = await DataOf(window, src);

        Hover(window, CenterOf(folders[0], window), data);
        Assert.Equal([true, false], folders.Select(r => ((FileItemViewModel)r.DataContext!).IsDropTarget));

        Hover(window, CenterOf(folders[1], window), data);
        Assert.Equal([false, true], folders.Select(r => ((FileItemViewModel)r.DataContext!).IsDropTarget));
    }

    [AvaloniaFact]
    public async Task DragEnter_highlights_like_DragOver()
    {
        var src = File_("a.txt", "elsewhere");
        var sub = Folder("sub");
        var window = await Ready();
        var row = Rows(ListOf(window)).Single(r => ((FileItemViewModel)r.DataContext!).Path == sub);
        var point = CenterOf(row, window);
        var data = await DataOf(window, src);
        // 목록이 정한 효과를 창에서 읽는다 (목록 처리기 뒤에 불린다)
        DragDropEffects? enter = null, over = null;
        window.AddHandler(DragDrop.DragEnterEvent, (_, e) => enter = e.DragEffects,
            global::Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        window.AddHandler(DragDrop.DragOverEvent, (_, e) => over = e.DragEffects,
            global::Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);

        // 들어오기만 해도 (자식 요소 위를 지날 때도 들어오기가 온다) 그 줄을 강조한다
        window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
        Assert.True(((FileItemViewModel)row.DataContext!).IsDropTarget);

        window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Copy | DragDropEffects.Move, RawInputModifiers.None);
        Assert.True(((FileItemViewModel)row.DataContext!).IsDropTarget);
        Assert.Equal(DragDropEffects.Move, over);
        Assert.Equal(over, enter);
    }

    [AvaloniaFact]
    public async Task Leaving_clears_the_highlight()
    {
        var src = File_("a.txt", "elsewhere");
        var sub = Folder("sub");
        var window = await Ready();
        var row = Rows(ListOf(window)).Single(r => ((FileItemViewModel)r.DataContext!).Path == sub);
        var data = await DataOf(window, src);

        Hover(window, CenterOf(row, window), data);
        Assert.True(((FileItemViewModel)row.DataContext!).IsDropTarget);
        window.DragDrop(new Point(1, 1), RawDragEventType.DragLeave, data, DragDropEffects.Copy, RawInputModifiers.None);

        Assert.False(((FileItemViewModel)row.DataContext!).IsDropTarget);
    }

    [AvaloniaFact]
    public async Task Drop_is_ignored_in_edit_mode()
    {
        var src = File_("a.txt", "elsewhere");
        var sub = Folder("sub");
        var window = await Ready();
        var row = Rows(ListOf(window)).Single(r => ((FileItemViewModel)r.DataContext!).Path == sub);
        var data = await DataOf(window, src);
        window.SetEditMode(true);

        Hover(window, CenterOf(row, window), data);
        Drop(window, CenterOf(row, window), data);

        Assert.Empty(Transfers());
        Assert.False(((FileItemViewModel)row.DataContext!).IsDropTarget);
    }

    [AvaloniaFact]
    public async Task Drops_are_not_accepted_without_platform_support()
    {
        var window = await Ready(canAct: false);

        Assert.False(DragDrop.GetAllowDrop(ListOf(window)));
        Assert.False(DragDrop.GetAllowDrop(SidebarOf(window)));
    }

    [AvaloniaFact]
    public async Task Small_movement_does_not_start_a_drag()
    {
        File_("a.txt");
        var window = await Ready();
        var started = 0;
        window.DragRunner = (_, _, _) =>
        {
            started++;
            return Task.FromResult(DragDropEffects.None);
        };
        var point = CenterOf(Rows(ListOf(window))[0], window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(3, 3));
        Pump(window);
        window.MouseUp(point + new Point(3, 3), MouseButton.Left);

        Assert.Equal(0, started);
    }

    [AvaloniaFact]
    public async Task Moving_past_the_threshold_drags_the_whole_selection()
    {
        var a = File_("a.txt");
        var b = File_("b.txt");
        File_("c.txt");
        var window = await Ready();
        var list = ListOf(window);
        list.SelectedItems!.Add(VmOf(window).Items[0]);
        list.SelectedItems.Add(VmOf(window).Items[1]);
        IReadOnlyList<string>? dragged = null;
        var allowed = DragDropEffects.None;
        window.DragRunner = (_, data, effects) =>
        {
            dragged = FileWidgetWindow.LocalPaths(data.TryGetFiles());
            allowed = effects;
            return Task.FromResult(DragDropEffects.None);
        };
        var point = CenterOf(Rows(list)[1], window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(10, 0), RawInputModifiers.LeftMouseButton);
        for (var i = 0; i < 100 && dragged is null; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
        window.MouseUp(point + new Point(10, 0), MouseButton.Left);

        Assert.Equal([a, b], dragged);
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, allowed);
        // 끌기가 시작되었으니 놓을 때 선택이 b 하나로 줄지 않는다
        Assert.Equal(["a.txt", "b.txt"], window.SelectedItems().Select(i => i.Name));
    }

    [AvaloniaFact]
    public async Task Moving_without_a_button_does_not_start_a_drag()
    {
        File_("a.txt");
        var window = await Ready();
        var started = 0;
        window.DragRunner = (_, _, _) =>
        {
            started++;
            return Task.FromResult(DragDropEffects.None);
        };
        var point = CenterOf(Rows(ListOf(window))[0], window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(10, 0)); // 버튼 상태 없음: 놓음 알림을 놓친 경우와 같다
        Pump(window);
        await Task.Delay(50);
        Pump(window);
        window.MouseMove(point + new Point(20, 0), RawInputModifiers.LeftMouseButton);
        await Task.Delay(50);
        Pump(window);

        Assert.Equal(0, started); // 한 번 버튼 없이 움직였으면 누르기는 끝난 것으로 본다
    }

    [AvaloniaFact]
    public async Task A_failing_drag_start_is_reported_in_the_status_bar()
    {
        File_("a.txt");
        var window = await Ready();
        window.DragRunner = (_, _, _) => throw new InvalidOperationException("drag boom");
        var point = CenterOf(Rows(ListOf(window))[0], window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point + new Point(10, 0), RawInputModifiers.LeftMouseButton);
        await WaitFor(() => VmOf(window).Error is not null);

        Assert.Equal("drag boom", VmOf(window).Error);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
        Assert.True(condition());
    }
}
