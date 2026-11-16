using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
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

/// <summary>파일 위젯 창(보기)과 컨트롤러. 화면 없는 창에 가짜 플랫폼·셸·아이콘을 붙이고, 설정과 폴더는 임시 폴더에 둔다.</summary>
public sealed class FileWidgetWindowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-fw-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly CountingSettings _settings;
    private readonly FakeFileShell _shell = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeTheme _theme = new();
    private readonly FakeWidgetPlatform _platform = new();
    private readonly List<FileWidgetController> _controllers = [];

    public FileWidgetWindowTests()
    {
        Directory.CreateDirectory(_dir);
        _settingsPath = Path.Combine(_dir, "settings.json");
        _settings = new CountingSettings(new SettingsStore(_settingsPath));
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

    /// <summary>1920×1080 @100% 주 화면 하나 (작업 영역은 아래 작업 표시줄 40 px을 뺀 것).</summary>
    private static IReadOnlyList<ScreenArea> Screen() =>
        [new ScreenArea(new SnapRect(0, 0, 1920, 1080), new SnapRect(0, 0, 1920, 1040), 1, true)];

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

    /// <summary>레이아웃에 폴더를 넣고(layout으로 더 바꿀 수 있다) 컨트롤러를 만든다. 위치를 정해 두면 첫 실행 저장이 끼지 않는다.</summary>
    private FileWidgetController Create(string[]? folders = null, Action<FileWidgetLayout>? layout = null,
        Func<IReadOnlyList<ScreenArea>>? screens = null)
    {
        var l = _settings.Current.FileWidget;
        l.Visible = true;
        l.Folders = [.. folders ?? [Folder()]];
        l.Left = 100;
        l.Top = 50;
        layout?.Invoke(l);
        var vm = new FileWidgetViewModel(new FileIconCache(new FakeFileIcons()), _shell, NaturalNameComparer.Instance,
            NullLogger<FileWidgetViewModel>.Instance);
        var c = new FileWidgetController(_settings, _theme, vm, _shell, _dialogs, new FakeCapabilities(), _platform,
            NullLogger<FileWidgetController>.Instance)
        {
            ScreensOverride = screens ?? Screen,
            RecreateDelay = TimeSpan.FromMilliseconds(1),
            SaveDelay = TimeSpan.FromMilliseconds(30),
        };
        _controllers.Add(c);
        return c;
    }

    private AppSettings Reload() => new SettingsStore(_settingsPath).Current;

    private static Color BrushColor(Window window, string key) => ((ISolidColorBrush)window.Resources[key]!).Color;

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static FileWidgetViewModel VmOf(FileWidgetWindow window) => (FileWidgetViewModel)window.DataContext!;

    /// <summary>창을 띄우고 첫 폴더 읽기와 배치를 끝낸다.</summary>
    private static async Task<FileWidgetWindow> Ready(FileWidgetController c)
    {
        c.Initialize();
        var window = c.CurrentWindow!;
        await Loaded(window);
        return window;
    }

    private static async Task Loaded(FileWidgetWindow window)
    {
        if (VmOf(window).PendingLoad is { } load)
            await load;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5);
        }
        Assert.True(condition(), "timed out waiting for " + what);
    }

    private static List<ListBoxItem> RowsOf(Window window, string list) =>
        [.. window.FindControl<ListBox>(list)!.GetVisualDescendants().OfType<ListBoxItem>()];

    [AvaloniaFact]
    public void No_folders_means_no_window()
    {
        var c = Create(layout: l => l.Folders = []);

        c.Initialize();
        c.SetEditMode(true);
        c.Update(l => l.Opacity = 0.5);

        Assert.Null(c.CurrentWindow);
    }

    [AvaloniaFact]
    public void Hidden_layout_creates_no_window_and_hides_an_existing_one()
    {
        var c = Create();
        c.Initialize();
        Assert.True(c.CurrentWindow!.IsVisible);

        c.Update(l => l.Visible = false);

        Assert.False(c.CurrentWindow!.IsVisible);
        c.Update(l => l.Visible = true);
        Assert.True(c.CurrentWindow!.IsVisible);
    }

    [AvaloniaFact]
    public void Widget_is_activatable_and_not_click_through()
    {
        var c = Create();

        c.Initialize();
        c.SetEditMode(true);
        c.SetEditMode(false);

        Assert.NotEmpty(_platform.Applied);
        Assert.True(_platform.Applied[^1].Options.Activatable);
        Assert.NotEmpty(_platform.ClickThrough);
        Assert.All(_platform.ClickThrough, call => Assert.False(call.Enabled));
    }

    [AvaloniaFact]
    public void First_run_position_matches_wpf()
    {
        var c = Create(layout: l =>
        {
            l.Left = double.NaN;
            l.Top = double.NaN;
        });

        c.Initialize();

        // WPF: 작업 영역 왼쪽 위 + (남는 너비·높이) * 0.3
        var expectedLeft = (1920 - 620) * 0.3;
        var expectedTop = (1040 - 400) * 0.3;
        var window = c.CurrentWindow!;
        Assert.Equal(new PixelPoint((int)Math.Round(expectedLeft), (int)Math.Round(expectedTop)), window.Position);
        var saved = Reload().FileWidget;
        Assert.Equal(expectedLeft, saved.Left, 6);
        Assert.Equal(expectedTop, saved.Top, 6);
        Assert.Equal(620, window.Width, 6);
        Assert.Equal(400, window.Height, 6);
    }

    [AvaloniaFact]
    public void Saved_position_from_wpf_is_restored()
    {
        // 2880×1800 @175% 주 화면: 설정 파일의 DIP에 배율을 곱한 픽셀 위치여야 한다
        IReadOnlyList<ScreenArea> screens =
            [new ScreenArea(new SnapRect(0, 0, 2880, 1800), new SnapRect(0, 0, 2880, 1760), 1.75, true)];
        var c = Create(layout: l =>
        {
            l.Left = 372.57;
            l.Top = 12.57;
            l.Width = 500;
            l.Height = 300;
        }, screens: () => screens);

        c.Initialize();

        var expected = WidgetPlacement.ToPixels(372.57, 12.57, screens);
        var window = c.CurrentWindow!;
        Assert.Equal(new PixelPoint(expected.X, expected.Y), window.Position);
        Assert.InRange(window.Position.X, 651, 653);
        Assert.Equal(500, window.Width, 6);
        Assert.Equal(300, window.Height, 6);
    }

    [AvaloniaFact]
    public async Task Navigating_saves_once_after_the_delay()
    {
        File_("a.txt", "sub");
        var c = Create();
        c.SaveDelay = TimeSpan.FromMilliseconds(150);
        var window = await Ready(c);
        var vm = VmOf(window);
        var before = _settings.Saves;

        // 폴더 이동·정렬을 몇 번 해도 설정 파일은 한 번만 쓴다
        vm.Navigate(Folder("sub"));
        vm.SetSort(FileSortColumn.Extension, true);
        vm.ResizeExtensionColumn(120);
        vm.CommitColumnWidth();
        Assert.Equal(before, _settings.Saves);
        Assert.True(c.SavePending);

        await WaitFor(() => _settings.Saves > before, "the delayed save");
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before + 1, _settings.Saves);
        Assert.False(c.SavePending);
        var saved = Reload().FileWidget;
        Assert.Equal(Folder("sub"), saved.CurrentFolder);
        Assert.Equal(FileSortColumn.Extension, saved.SortBy);
        Assert.True(saved.SortDescending);
        Assert.Equal(120, saved.ExtensionColumnWidth);
    }

    [AvaloniaFact]
    public async Task Dispose_saves_a_pending_folder_change()
    {
        Folder("sub");
        var c = Create();
        c.SaveDelay = TimeSpan.FromHours(1);
        var window = await Ready(c);
        var vm = VmOf(window);
        vm.Navigate(Folder("sub"));
        Assert.True(c.SavePending);
        Assert.NotEqual(Folder("sub"), Reload().FileWidget.CurrentFolder);

        c.Dispose();

        Assert.Equal(Folder("sub"), Reload().FileWidget.CurrentFolder);
    }

    [AvaloniaTheory]
    [InlineData(WidgetStyle.Dark, "#FF1F2023", "#33FFFFFF", "#FFF3F4F6", "#FF9AA1AC", "#1AFFFFFF", "#50FFFFFF")]
    [InlineData(WidgetStyle.Light, "#FFF9FAFB", "#1F000000", "#FF1A1A1A", "#FF5F6672", "#14000000", "#40000000")]
    [InlineData(WidgetStyle.Glass, "#66000000", "#40FFFFFF", "#FFFFFFFF", "#FFD6DCE5", "#26FFFFFF", "#50FFFFFF")]
    public void Style_table_matches_wpf(WidgetStyle style, string background, string border, string text, string subtle,
        string divider, string scrollThumb)
    {
        var c = Create(layout: l =>
        {
            l.Style = style;
            l.Opacity = 1;
        });

        c.Initialize();

        var window = c.CurrentWindow!;
        Assert.Equal(Color.Parse(background), BrushColor(window, "FwBackground"));
        Assert.Equal(Color.Parse(border), BrushColor(window, "FwBorder"));
        Assert.Equal(Color.Parse(text), BrushColor(window, "FwText"));
        Assert.Equal(Color.Parse(subtle), BrushColor(window, "FwSubtle"));
        Assert.Equal(Color.Parse(divider), BrushColor(window, "FwDivider"));
        // 앱 공용 스크롤바 색을 위젯 스타일로 덮어쓴다
        Assert.Equal(Color.Parse(scrollThumb), BrushColor(window, "StrongStrokeBrush"));
        Assert.Equal(Color.Parse(subtle), BrushColor(window, "SubtleTextBrush"));
        Assert.Equal(Color.FromRgb(0x00, 0x78, 0xD4), BrushColor(window, "AccentBrush"));
        Assert.Equal(Color.FromRgb(0x00, 0x78, 0xD4), BrushColor(window, "FwAccent"));
        var light = style == WidgetStyle.Light;
        Assert.Equal(Color.FromArgb(light ? (byte)0x38 : (byte)0x55, 0x00, 0x78, 0xD4), BrushColor(window, "FwSelected"));
        Assert.Equal(Color.FromArgb(light ? (byte)0x4C : (byte)0x70, 0x00, 0x78, 0xD4), BrushColor(window, "FwSelectedHover"));
    }

    [AvaloniaFact]
    public void Background_opacity_scales_only_the_background()
    {
        var c = Create(layout: l => l.Opacity = 0.5);

        c.Initialize();

        var window = c.CurrentWindow!;
        Assert.InRange(BrushColor(window, "FwBackground").A, 127, 128);
        Assert.Equal(0xFF, BrushColor(window, "FwText").A);
        c.Update(l => l.Opacity = 0);
        Assert.Equal(1, BrushColor(window, "FwBackground").A);
        Assert.InRange(BrushColor(window, "FwBorder").A, 15, 16);
    }

    [AvaloniaFact]
    public async Task Rows_show_name_and_extension_columns()
    {
        File_("report.txt");
        File_("Notes.MD");
        Folder("docs");
        var c = Create();
        var window = await Ready(c);
        var vm = VmOf(window);

        var rows = RowsOf(window, "FileList");

        Assert.Equal(3, rows.Count);
        Assert.Equal(["docs", "Notes", "report"], rows.Select(r => ((FileItemViewModel)r.DataContext!).DisplayName).ToArray());
        var list = window.FindControl<ListBox>("FileList")!;
        foreach (var row in rows)
        {
            var item = (FileItemViewModel)row.DataContext!;
            var texts = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible).ToList();
            var name = texts.Single(t => t.Text == item.DisplayName);
            var extension = texts.SingleOrDefault(t => t.Text == item.Extension && item.Extension.Length > 0);
            Assert.Equal(28, row.Bounds.Height, 6); // 줄 26 + 위아래 테두리 1씩 (WPF와 같다)
            Assert.Equal(26, row.GetVisualDescendants().OfType<Panel>().First(p => p.Height == 26).Bounds.Height, 6);
            if (extension is not null)
            {
                // 확장자 칸은 오른쪽 끝에 ExtensionColumn 너비로 붙고, 이름은 그 왼쪽에서 잘린다
                var extensionLeft = extension.TranslatePoint(new Point(0, 0), window)!.Value.X;
                var listRight = list.TranslatePoint(new Point(list.Bounds.Width, 0), window)!.Value.X;
                Assert.Equal(listRight - 4 - 1 - vm.ExtensionColumn + 8, extensionLeft, 1); // 줄 여백 4, 테두리 1, 칸 안 여백 8
                Assert.True(name.TranslatePoint(new Point(name.Bounds.Width, 0), window)!.Value.X <= extensionLeft);
            }
        }
        // 머리글의 확장자 칸도 같은 너비
        var header = window.FindControl<Panel>("ExtensionHeader")!;
        Assert.Equal(vm.ExtensionColumn, header.Bounds.Width, 6);
        Assert.Equal(96, vm.ExtensionColumn, 6);
    }

    [AvaloniaFact]
    public async Task Toolbar_buttons_are_30_dip_like_wpf()
    {
        var c = Create();
        var window = await Ready(c);
        var vm = VmOf(window);
        Button ByCommand(object command) =>
            window.GetVisualDescendants().OfType<Button>().First(b => ReferenceEquals(b.Command, command));

        // WPF FwToolButton: 30×30
        foreach (var button in new object[] { vm.GoBackCommand, vm.GoForwardCommand, vm.GoUpCommand, vm.RefreshCommand }.Select(ByCommand))
        {
            Assert.Equal(30, button.Bounds.Width, 6);
            Assert.Equal(30, button.Bounds.Height, 6);
        }
        // 주소 상자: 카드 안쪽(테두리 1 안) 왼쪽에서 도구 모음 여백 6 + 버튼 3개 + 여백 6
        var card = window.FindControl<Border>("Card")!;
        var content = (Control)card.Child!;
        var address = (Control)window.FindControl<ScrollViewer>("CrumbScroller")!.Parent!;
        Assert.Equal(6 + 3 * 30 + 6, address.TranslatePoint(new Point(0, 0), content)!.Value.X, 1);
    }

    [AvaloniaFact]
    public async Task Sort_glyph_sits_at_the_right_end_of_the_column_header()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        var vm = VmOf(window);
        Assert.NotEqual("", vm.NameSortGlyph); // 기본은 이름순

        var header = window.GetVisualDescendants().OfType<Button>()
            .First(b => ReferenceEquals(b.Command, vm.SortCommand) && Equals(b.CommandParameter, FileSortColumn.Name));
        var texts = header.GetVisualDescendants().OfType<TextBlock>().ToList();
        var glyph = texts.Single(t => t.Text == vm.NameSortGlyph);
        var title = texts.Single(t => t.Text != vm.NameSortGlyph);

        // WPF: 글리프는 머리글 오른쪽 끝 (버튼 안 여백 8 + 글리프 여백 4), 제목 바로 옆이 아니다
        var glyphRight = glyph.TranslatePoint(new Point(glyph.Bounds.Width, 0), header)!.Value.X;
        Assert.Equal(header.Bounds.Width - 8 - 4, glyphRight, 1);
        // 제목 칸은 남는 너비를 다 차지하므로 글자 끝은 원하는 크기(DesiredSize)로 잰다
        var titleRight = title.TranslatePoint(new Point(title.DesiredSize.Width, 0), header)!.Value.X;
        Assert.True(glyph.TranslatePoint(new Point(0, 0), header)!.Value.X - titleRight > 50,
            $"glyph should be far from the title (title right {titleRight}, glyph right {glyphRight}, header {header.Bounds.Width})");
    }

    [AvaloniaFact]
    public async Task Row_visuals_follow_the_view_model()
    {
        // 리눅스는 이름이 점으로 시작해야 숨김이다. Windows는 아래 속성으로 숨김 표시한다.
        var hidden = File_(".secret.txt");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        File_("shown.txt");
        Folder("docs");
        _shell.ViewSettings = new FileViewSettings(true, false, true);
        var c = Create();
        var window = await Ready(c);
        var rows = RowsOf(window, "FileList");
        var byName = rows.ToDictionary(r => ((FileItemViewModel)r.DataContext!).Name);

        // 숨김 항목은 흐리게
        Assert.Equal(0.6, ((Visual)byName[".secret.txt"].GetVisualDescendants().OfType<Panel>().First(p => p.Height == 26)).Opacity, 6);
        Assert.Equal(1, byName["shown.txt"].GetVisualDescendants().OfType<Panel>().First(p => p.Height == 26).Opacity, 6);

        // 선택하면 강조색 바탕, 올려 두면 옅게
        var list = window.FindControl<ListBox>("FileList")!;
        list.SelectedItem = byName["shown.txt"].DataContext;
        window.UpdateLayout();
        var face = byName["shown.txt"].GetVisualDescendants().OfType<Border>().First(b => b.Name == "Face");
        Assert.Equal(BrushColor(window, "FwSelected"), ((ISolidColorBrush)face.Background!).Color);

        // 끌어 놓을 폴더: drop 클래스가 붙고 강조 테두리가 그려진다
        var docs = (FileItemViewModel)byName["docs"].DataContext!;
        var drop = byName["docs"].GetVisualDescendants().OfType<Border>().First(b => b.IsHitTestVisible == false && b.CornerRadius.TopLeft == 4);
        Assert.DoesNotContain("drop", drop.Classes);
        docs.IsDropTarget = true;
        window.UpdateLayout();
        Assert.Contains("drop", drop.Classes);
        Assert.Equal(BrushColor(window, "FwAccent"), ((ISolidColorBrush)drop.BorderBrush!).Color);
        Assert.Equal(BrushColor(window, "FwSelected"), ((ISolidColorBrush)drop.Background!).Color);

        // 이름 바꾸는 중이면 입력 상자가 보인다
        var box = byName["shown.txt"].GetVisualDescendants().OfType<TextBox>().Single();
        Assert.False(box.IsVisible);
        ((FileItemViewModel)byName["shown.txt"].DataContext!).IsRenaming = true;
        Assert.True(box.IsVisible);
    }

    [AvaloniaFact]
    public async Task Large_folder_creates_only_visible_rows()
    {
        for (var i = 0; i < 2000; i++)
            File_($"file{i:D4}.txt");
        var c = Create();
        var window = await Ready(c);

        var rows = RowsOf(window, "FileList");

        Assert.Equal(2000, VmOf(window).Items.Count);
        Assert.InRange(rows.Count, 1, 99);

        // 스크롤바는 내용 위에 폭 6으로 겹쳐 뜨고, 막대 색은 창 리소스에서 온다
        var list = window.FindControl<ListBox>("FileList")!;
        var bar = list.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Orientation == global::Avalonia.Layout.Orientation.Vertical);
        Assert.True(bar.IsVisible);
        Assert.Equal(6, bar.Bounds.Width, 6);
        Assert.True(bar.Maximum > 0);
        var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
        var presenter = scroller.GetVisualDescendants().OfType<global::Avalonia.Controls.Presenters.ScrollContentPresenter>().First();
        Assert.Equal(scroller.Bounds.Width, presenter.Bounds.Width, 6); // 겹쳐 뜨므로 내용 폭이 줄지 않는다
        var barBorder = bar.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Bar");
        Assert.Equal(BrushColor(window, "StrongStrokeBrush"), ((ISolidColorBrush)barBorder.Background!).Color);

        // 스크롤하면 막대가 따라가고 다른 줄이 만들어진다 (줄 수는 그대로 적다)
        scroller.Offset = new Vector(0, 28 * 1000);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(bar.Value > 0);
        Assert.InRange(RowsOf(window, "FileList").Count, 1, 99);
        Assert.Contains(RowsOf(window, "FileList"), r => ((FileItemViewModel)r.DataContext!).Name.StartsWith("file10", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Long_breadcrumb_scrolls_to_the_current_folder()
    {
        string[] parts = ["alpha-folder-one", "bravo-folder-two", "charlie-folder-three", "delta-folder-four", "echo-folder-five", "foxtrot-six"];
        var deep = Folder(parts);
        var c = Create(folders: [Folder()], layout: l =>
        {
            l.CurrentFolder = deep;
            l.Width = FileWidgetLayout.MinWidth;
            l.Height = 300;
        });
        var window = await Ready(c);
        var scroller = window.FindControl<ScrollViewer>("CrumbScroller")!;

        await WaitFor(() => scroller.Extent.Width > scroller.Viewport.Width && scroller.Offset.X > 0, "the breadcrumb to scroll");

        Assert.Equal(parts.Length + 1, VmOf(window).Breadcrumbs.Count);
        Assert.Equal(scroller.Extent.Width - scroller.Viewport.Width, scroller.Offset.X, 1);

        // 더 깊이 들어가도 끝(지금 폴더)이 보인다
        VmOf(window).Navigate(Folder([.. parts, "golf-seven"]));
        await Loaded(window);
        await WaitFor(() => Math.Abs(scroller.Extent.Width - scroller.Viewport.Width - scroller.Offset.X) < 1, "the breadcrumb end");
    }

    [AvaloniaFact]
    public async Task Clicking_a_breadcrumb_opens_that_folder()
    {
        var sub = Folder("sub");
        var c = Create(layout: l => l.CurrentFolder = sub);
        var window = await Ready(c);
        var vm = VmOf(window);
        Assert.Equal(sub, vm.CurrentPath);
        var buttons = window.FindControl<ScrollViewer>("CrumbScroller")!.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);

        var point = CenterOf(buttons[0], window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Assert.Equal(Folder(), vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task Dragging_the_column_grip_changes_the_width_and_saves()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        var vm = VmOf(window);
        var grip = window.FindControl<Thumb>("ColumnGrip")!;
        Assert.Equal(96, vm.ExtensionColumn, 6);
        var start = CenterOf(grip, window);
        await WaitFor(() => !c.SavePending, "the first folder save"); // 처음 폴더를 연 저장이 끝난 뒤부터 센다
        var before = _settings.Saves;

        // 왼쪽으로 30 끌면 확장자 열이 30 넓어진다
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-30, 0));
        Assert.Equal(126, vm.ExtensionColumnWidth, 6);
        Assert.Equal(126, window.FindControl<Panel>("ExtensionHeader")!.Bounds.Width, 6);
        window.MouseUp(start + new Point(-30, 0), MouseButton.Left);

        await WaitFor(() => _settings.Saves > before, "the column width save");
        Assert.Equal(126, Reload().FileWidget.ExtensionColumnWidth, 6);
        // 줄의 확장자 칸도 따라서 넓어진다
        window.UpdateLayout();
        var rowBorder = RowsOf(window, "FileList")[0].GetVisualDescendants().OfType<Border>().First(b => b.Width == 126);
        Assert.Equal(126, rowBorder.Bounds.Width, 6);
    }

    [AvaloniaFact]
    public async Task Column_grip_with_several_moves_follows_the_pointer()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        var vm = VmOf(window);
        var grip = window.FindControl<Thumb>("ColumnGrip")!;
        var start = CenterOf(grip, window);

        // 열이 넓어지면 손잡이가 왼쪽으로 옮겨 가므로, 포인터가 처음 누른 곳에서 얼마나 움직였는지로 너비를 정한다
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-20, 0));
        window.UpdateLayout();
        Assert.Equal(116, vm.ExtensionColumnWidth, 6);
        window.MouseMove(start + new Point(-40, 0));
        window.UpdateLayout();
        Assert.Equal(136, vm.ExtensionColumnWidth, 6);
        window.MouseMove(start + new Point(-10, 0));
        window.UpdateLayout();
        Assert.Equal(106, vm.ExtensionColumnWidth, 6);
        window.MouseUp(start + new Point(-10, 0), MouseButton.Left);
    }

    [AvaloniaFact]
    public async Task Sidebar_press_released_outside_does_not_block_arrow_keys()
    {
        var a = Folder("a");
        var b = Folder("b");
        var c = Create(folders: [a, b]);
        var window = await Ready(c);
        var vm = VmOf(window);
        var rows = RowsOf(window, "SidebarList");
        var inside = CenterOf(rows[0], window);

        // 왼쪽 목록에서 누른 채 밖으로 끌어 놓는다
        window.MouseDown(inside, MouseButton.Left);
        var outside = new Point(window.Width - 20, 150);
        window.MouseMove(outside);
        window.MouseUp(outside, MouseButton.Left);
        await Loaded(window);
        Assert.Equal(a, vm.CurrentPath);

        rows[0].Focus();
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        await Loaded(window);

        Assert.Equal(b, vm.CurrentPath);
    }

    [AvaloniaFact]
    public async Task Edit_mode_blocks_the_list()
    {
        File_("a.txt");
        File_("b.txt");
        var c = Create();
        var window = await Ready(c);
        var rows = RowsOf(window, "FileList");
        var point = CenterOf(rows[0], window);

        // 편집 모드가 아니면 눌러서 고른다
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Equal(["a.txt"], window.SelectedItems().Select(i => i.Name).ToArray());
        window.FindControl<ListBox>("FileList")!.UnselectAll();
        Assert.Empty(window.SelectedItems());

        c.SetEditMode(true);
        window.UpdateLayout();
        Assert.True(window.FindControl<Grid>("EditOverlay")!.IsVisible);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Assert.Empty(window.SelectedItems()); // 덮개가 막아서 선택되지 않는다

        c.SetEditMode(false);
        window.UpdateLayout();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Single(window.SelectedItems());
    }

    [AvaloniaFact]
    public async Task Selected_items_come_back_in_list_order()
    {
        File_("a.txt");
        File_("b.txt");
        File_("c.txt");
        var c = Create();
        var window = await Ready(c);
        var list = window.FindControl<ListBox>("FileList")!;
        var vm = VmOf(window);

        list.SelectedItems!.Add(vm.Items[2]);
        list.SelectedItems.Add(vm.Items[0]);

        Assert.Equal(["a.txt", "c.txt"], window.SelectedItems().Select(i => i.Name).ToArray());
        Assert.Equal(2, vm.SelectedCount);
    }

    [AvaloniaFact]
    public async Task Resizing_keeps_the_minimum_size()
    {
        var c = Create();
        var window = await Ready(c);
        c.SetEditMode(true);
        window.Position = new PixelPoint(300, 200);
        window.UpdateLayout();
        var raised = 0;
        window.MovedOrResized += (_, _) => raised++;

        // 오른쪽 아래 모서리(22 DIP 안)에서 누르고 멀리 끌기
        window.MouseDown(new Point(window.Width - 5, window.Height - 5), MouseButton.Left);
        window.MouseMove(new Point(-500, -500));
        window.MouseUp(new Point(-500, -500), MouseButton.Left);

        Assert.Equal(FileWidgetLayout.MinWidth, window.Width, 6);
        Assert.Equal(FileWidgetLayout.MinHeight, window.Height, 6);
        Assert.Equal(1, raised);
        Assert.Equal(FileWidgetLayout.MinWidth, c.Layout.Width, 6);
        Assert.Equal(FileWidgetLayout.MinHeight, c.Layout.Height, 6);
        c.SetEditMode(false); // 기다리던 저장을 바로 한다
        Assert.Equal(FileWidgetLayout.MinWidth, window.Width, 6);
        var saved = Reload().FileWidget;
        Assert.Equal(FileWidgetLayout.MinWidth, saved.Width, 6);
        var (left, top) = WidgetPlacement.ToDips(300, 200, Screen());
        Assert.Equal(left, saved.Left, 6);
        Assert.Equal(top, saved.Top, 6);
    }

    [AvaloniaFact]
    public async Task Language_change_updates_visible_text()
    {
        File_("a.txt");
        var c = Create();
        var window = await Ready(c);
        string Texts() => string.Join("|", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Assert.Contains("Add folder", Texts());
        Assert.Contains("Extension", Texts());
        Assert.Contains("1 item", Texts());
        var back = window.GetVisualDescendants().OfType<Button>().First(b => ReferenceEquals(b.Command, VmOf(window).GoBackCommand));
        Assert.Equal("Back (Alt+Left)", ToolTip.GetTip(back));

        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);
            Dispatcher.UIThread.RunJobs();

            Assert.Contains("폴더 추가", Texts());
            Assert.Contains("확장자", Texts());
            Assert.Contains("항목 1개", Texts());
            Assert.Equal("뒤로 (Alt+←)", ToolTip.GetTip(back));
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public async Task Sidebar_follows_the_current_folder_and_clicking_navigates()
    {
        var a = Folder("a");
        var b = Folder("b");
        File_("in-b.txt", "b");
        var c = Create(folders: [a, b]);
        var window = await Ready(c);
        var vm = VmOf(window);
        var sidebar = window.FindControl<ListBox>("SidebarList")!;
        Assert.Equal(a, vm.CurrentPath);
        Assert.Same(vm.CurrentRoot, sidebar.SelectedItem);
        var rows = RowsOf(window, "SidebarList");
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(28, r.GetVisualDescendants().OfType<Panel>().First(p => p.Height == 28).Bounds.Height, 6));

        // 줄을 누르면 그 폴더로 간다
        var point = CenterOf(rows[1], window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await Loaded(window);

        Assert.Equal(b, vm.CurrentPath);
        Assert.Same(vm.CurrentRoot, sidebar.SelectedItem);
        Assert.Equal(["in-b.txt"], vm.Items.Select(i => i.Name).ToArray());

        // 눌러서 고른 뒤에도 선택은 CurrentRoot를 따른다 (다른 곳에서 폴더가 바뀐 경우)
        vm.Navigate(a);
        Assert.Equal(vm.Folders[0], sidebar.SelectedItem);
        vm.GoBack();
        Assert.Equal(vm.Folders[1], sidebar.SelectedItem);

        // 지금 폴더를 다시 눌러도 이동 기록이 늘지 않는다
        var back = vm.GoBackCommand.CanExecute(null);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Equal(back, vm.GoBackCommand.CanExecute(null));
        Assert.Equal(b, vm.CurrentPath);
        // 선택된 줄은 왼쪽 막대가 보인다
        var pill = rows[1].GetVisualDescendants().OfType<Border>().First(x => x.Name == "Pill");
        Assert.True(pill.IsVisible);
        Assert.False(rows[0].GetVisualDescendants().OfType<Border>().First(x => x.Name == "Pill").IsVisible);
    }

    [AvaloniaFact]
    public async Task Arrow_keys_in_the_sidebar_navigate()
    {
        var a = Folder("a");
        var b = Folder("b");
        var c = Create(folders: [a, b]);
        var window = await Ready(c);
        var vm = VmOf(window);
        var sidebar = window.FindControl<ListBox>("SidebarList")!;
        var rows = RowsOf(window, "SidebarList");
        rows[0].Focus();
        window.UpdateLayout();
        Assert.True(sidebar.IsKeyboardFocusWithin);

        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        await Loaded(window);

        Assert.Equal(b, vm.CurrentPath);
        Assert.Same(vm.Folders[1], vm.CurrentRoot);
    }

    [AvaloniaFact]
    public async Task Add_folder_asks_for_folders_and_adds_them()
    {
        var extra = Folder("extra");
        _dialogs.Folders = [extra];
        var c = Create();
        var window = await Ready(c);
        var button = window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("fw-flat") && ToolTip.GetTip(b) as string == "Add a folder to this list");
        Assert.Equal(28, button.Bounds.Height, 6);
        var point = CenterOf(button, window);

        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);

        Assert.True(c.ContainsFolder(extra));
        Assert.Equal(2, c.Layout.Folders.Count);
        Assert.Equal(2, Reload().FileWidget.Folders.Count);
    }

    [AvaloniaFact]
    public async Task Message_and_status_show_for_an_empty_folder()
    {
        var c = Create();
        var window = await Ready(c);

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

        Assert.Contains("This folder is empty.", texts);
        Assert.Contains("0 items", texts);
    }
}
