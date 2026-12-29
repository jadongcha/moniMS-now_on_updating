using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.Views;
using MoniMS.Core.Localization;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>사진/GIF 위젯 창. 타이머는 기다리지 않고 타이머가 부르는 메서드(NextFrame, CheckCovered)를 직접 부른다.</summary>
public sealed class ImageWidgetWindowTests : IDisposable
{
    private readonly TestImages _images = new();
    private readonly ImageLoader _loader = TestLoaders.Create();
    private readonly List<Window> _windows = [];

    public void Dispose()
    {
        foreach (var w in _windows)
            w.Close();
        _images.Dispose();
    }

    /// <summary>프레임 3개(100, 300, 500 ms)인 4×2 GIF.</summary>
    private LoadedImage Gif() => _loader.Load(_images.Gif(4, 2,
        new GifFrame(0, 0, 4, 2, 0, DelayCs: 10),
        new GifFrame(0, 0, 4, 2, 1, DelayCs: 30),
        new GifFrame(0, 0, 4, 2, 2, DelayCs: 50)))!;

    private LoadedImage Png(int w = 200, int h = 100) => _loader.Load(_images.Png(w, h, SKColors.Blue))!;

    private ImageWidgetWindow Create(double width = 200, double height = 100)
    {
        var window = new ImageWidgetWindow { Width = width, Height = height };
        _windows.Add(window);
        return window;
    }

    /// <summary>해제된 Avalonia 비트맵은 크기를 읽을 수 없다.</summary>
    internal static bool IsDisposed(Bitmap bitmap)
    {
        try
        {
            _ = bitmap.PixelSize;
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static Image Picture(Window window) => window.GetVisualDescendants().OfType<Image>().Single();

    [AvaloniaFact]
    public void Animated_image_starts_with_the_first_delay()
    {
        var window = Create();
        window.ShowImage(Gif());
        Assert.False(window.IsAnimating); // 아직 보이지 않음

        window.Show();

        Assert.True(window.IsAnimating);
        Assert.Equal(0, window.FrameIndex);
        Assert.Equal(TimeSpan.FromMilliseconds(100), window.FrameInterval);
        Assert.True(window.IsCheckingCover);
        // 창 크기로 맞추기 전에는 가벼운 보간
        Assert.Equal(BitmapInterpolationMode.LowQuality, RenderOptions.GetBitmapInterpolationMode(Picture(window)));

        window.Hide();

        Assert.False(window.IsAnimating);
        Assert.False(window.IsCheckingCover);
    }

    [AvaloniaFact]
    public void Next_frame_uses_its_own_delay()
    {
        var window = Create();
        var gif = Gif();
        window.ShowImage(gif);
        window.Show();

        window.NextFrame();

        Assert.Equal(1, window.FrameIndex);
        Assert.Equal(TimeSpan.FromMilliseconds(300), window.FrameInterval);
        Assert.Same(gif.Frames[1], Picture(window).Source);

        window.NextFrame();
        window.NextFrame();

        Assert.Equal(0, window.FrameIndex); // 마지막 다음은 처음
        Assert.Equal(TimeSpan.FromMilliseconds(100), window.FrameInterval);
    }

    [AvaloniaFact]
    public void Still_image_does_not_animate()
    {
        var window = Create();
        var png = Png();
        window.ShowImage(png);
        window.Show();

        Assert.False(window.IsAnimating);
        Assert.False(window.IsCheckingCover);
        Assert.Equal(2.0, window.AspectRatio, 6);
        Assert.Same(png.First, Picture(window).Source);
        Assert.Equal(BitmapInterpolationMode.HighQuality, RenderOptions.GetBitmapInterpolationMode(Picture(window)));
    }

    [AvaloniaFact]
    public void Pause_stops_and_resume_continues_the_same_frame()
    {
        var window = Create();
        window.ShowImage(Gif());
        window.Show();
        window.NextFrame();

        window.SetPaused(true);

        Assert.False(window.IsAnimating);
        Assert.False(window.IsCheckingCover);
        Assert.Equal(1, window.FrameIndex);

        window.SetPaused(false);

        Assert.True(window.IsAnimating);
        Assert.Equal(1, window.FrameIndex);
        Assert.Equal(TimeSpan.FromMilliseconds(300), window.FrameInterval);
    }

    [AvaloniaFact]
    public void Covered_window_stops_animation()
    {
        var window = Create();
        window.ShowImage(Gif());
        window.Show();
        window.IsCovered = () => true;

        window.CheckCovered(); // 가려짐 확인 타이머(500 ms)가 부르는 것

        Assert.False(window.IsAnimating);
        Assert.True(window.IsCheckingCover); // 다시 보이는지 계속 확인한다
        Assert.Equal(TimeSpan.FromMilliseconds(500), window.CoverCheckInterval);

        window.IsCovered = () => false;
        window.CheckCovered();

        Assert.True(window.IsAnimating);
    }

    [AvaloniaFact]
    public void Edit_mode_ignores_covering()
    {
        var window = Create();
        window.ShowImage(Gif());
        window.Show();
        window.SetEditMode(true, Colors.Red);
        var calls = 0;
        window.IsCovered = () =>
        {
            calls++;
            return true;
        };

        window.CheckCovered();

        Assert.True(window.IsAnimating);
        Assert.Equal(0, calls);
    }

    [AvaloniaFact]
    public async Task ShowImage_null_disposes_the_previous_frames()
    {
        var window = Create();
        var gif = Gif();
        window.ShowImage(gif);
        window.Show();

        // 창 픽셀 크기(200×100)로 미리 맞춘 프레임
        await window.RescaleNowAsync();
        var display = Assert.IsType<LoadedImage>(window.Display);
        Assert.NotSame(gif, display);
        Assert.Equal(new PixelSize(200, 100), display.First.PixelSize);
        Assert.Same(display.First, Picture(window).Source);
        Assert.Equal(BitmapInterpolationMode.None, RenderOptions.GetBitmapInterpolationMode(Picture(window)));

        window.ShowImage(null);

        Assert.True(IsDisposed(gif.First));
        Assert.True(IsDisposed(display.First));
        Assert.Null(Picture(window).Source);
        Assert.Equal(0, window.AspectRatio);
        Assert.False(window.IsAnimating);
    }

    [AvaloniaFact]
    public void New_image_disposes_the_old_one_and_close_disposes_the_current()
    {
        var window = Create();
        var first = Png();
        var second = Png(100, 100);
        window.ShowImage(first);
        window.Show();

        window.ShowImage(second);

        Assert.True(IsDisposed(first.First));
        Assert.False(IsDisposed(second.First));

        window.Close();

        Assert.True(IsDisposed(second.First));
    }

    [AvaloniaFact]
    public void Edit_mode_shows_the_overlay_with_the_accent()
    {
        var window = Create();
        window.ShowImage(Png());
        window.Show();
        var accent = Color.FromRgb(0x11, 0x22, 0x33);
        var overlay = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "EditOverlay");
        var root = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "Root");
        Assert.False(overlay.IsVisible);

        window.SetEditMode(true, accent);
        window.UpdateLayout();

        Assert.True(overlay.IsVisible);
        Assert.Equal(Color.Parse("#40000000"), Assert.IsAssignableFrom<ISolidColorBrush>(root.Background).Color);
        var frame = overlay.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditFrame");
        var label = overlay.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditLabel");
        var grip = overlay.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Path>().Single();
        Assert.Equal(accent, Assert.IsAssignableFrom<ISolidColorBrush>(frame.BorderBrush).Color);
        Assert.Equal(accent, Assert.IsAssignableFrom<ISolidColorBrush>(label.Background).Color);
        Assert.Equal(accent, Assert.IsAssignableFrom<ISolidColorBrush>(grip.Fill).Color);
        Assert.Equal(Localizer.Instance["Image.EditHint"], label.GetVisualDescendants().OfType<TextBlock>().Single().Text);

        window.SetEditMode(false, accent);

        Assert.False(overlay.IsVisible);
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(root.Background).Color);
    }

    [AvaloniaFact]
    public void Appearance_sets_opacity_and_corners()
    {
        var window = Create();
        window.Show();
        var picture = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Picture");

        window.ApplyAppearance(0.01, -5);

        Assert.Equal(0.1, picture.Opacity, 6);
        Assert.Equal(new CornerRadius(0), picture.CornerRadius);
        Assert.True(picture.ClipToBounds);

        window.ApplyAppearance(0.5, 16);

        Assert.Equal(0.5, picture.Opacity, 6);
        Assert.Equal(new CornerRadius(16), picture.CornerRadius);
    }

    [AvaloniaFact]
    public void Resize_drag_keeps_the_aspect_ratio()
    {
        var window = Create(200, 100);
        window.ShowImage(Png());
        window.Show();
        window.SetEditMode(true, Colors.Red);
        // 창이 화면 (0, 0)이 아닌 곳에 있어도 창 사각형과 포인터를 같은 화면 좌표로 비교한다
        window.Position = new PixelPoint(300, 200);
        var start = window.Position;
        var raised = 0;
        window.MovedOrResized += (_, _) => raised++;

        // 오른쪽 아래 모서리(22 DIP 안)에서 누르고 화면 좌표로 +100, +10 끌기
        window.MouseDown(new Point(195, 95), MouseButton.Left);
        window.MouseMove(new Point(295, 105));

        // 오른쪽 아래 모서리: 가로가 더 많이 움직였으니 너비를 따르고, 높이는 비율(2:1)대로
        Assert.Equal(300, window.Width, 6);
        Assert.Equal(150, window.Height, 6);
        Assert.Equal(start, window.Position); // 왼쪽 위는 제자리
        Assert.Equal(0, raised);

        window.MouseUp(new Point(295, 105), MouseButton.Left);

        Assert.Equal(1, raised);

        // 끝난 뒤의 움직임은 크기를 바꾸지 않는다
        window.MouseMove(new Point(10, 10));
        Assert.Equal(300, window.Width, 6);
    }

    [AvaloniaFact]
    public void Left_edge_resize_reports_change_only_on_release()
    {
        var window = Create(200, 100);
        window.ShowImage(Png());
        window.Show();
        window.SetEditMode(true, Colors.Red);
        window.Position = new PixelPoint(300, 200);
        var start = window.Position;
        var raised = 0;
        window.MovedOrResized += (_, _) => raised++;

        // 왼쪽 가장자리(10 DIP 안)에서 누르고 왼쪽으로 두 번 끌기: 위치도 바뀌지만 크기 조절 중이라 알리지 않는다
        window.MouseDown(new Point(2, 50), MouseButton.Left);
        window.MouseMove(new Point(-18, 50));
        window.MouseMove(new Point(-38, 50));

        Assert.True(window.Position.X < start.X); // 전제: 왼쪽 변을 끌면 창이 왼쪽으로 옮겨진다
        Assert.True(window.Width > 200);
        Assert.Equal(0, raised);

        window.MouseUp(new Point(-38, 50), MouseButton.Left);

        Assert.Equal(1, raised); // 놓을 때 한 번만 저장한다
    }

    [AvaloniaFact]
    public void Resize_does_not_go_below_the_minimum()
    {
        var window = Create(200, 100);
        window.ShowImage(Png());
        window.Show();
        window.SetEditMode(true, Colors.Red);

        window.MouseDown(new Point(195, 95), MouseButton.Left);
        window.MouseMove(new Point(-500, -500));
        window.MouseUp(new Point(-500, -500), MouseButton.Left);

        // 짧은 쪽(높이)이 48 DIP
        Assert.Equal(96, window.Width, 6);
        Assert.Equal(48, window.Height, 6);
    }

    [AvaloniaFact]
    public void Moves_are_reported_from_position_changes_only_in_edit_mode()
    {
        var window = Create(200, 100);
        window.ShowImage(Png());
        window.Show();
        var raised = 0;
        window.MovedOrResized += (_, _) => raised++;

        window.MouseDown(new Point(100, 50), MouseButton.Left);
        window.MouseUp(new Point(100, 50), MouseButton.Left);
        window.Position = new PixelPoint(250, 150); // 편집 모드가 아니면 옮기는 것은 컨트롤러뿐
        Assert.Equal(0, raised);

        window.SetEditMode(true, Colors.Red);
        // 안쪽을 누르면 OS에 이동을 맡긴다. Windows는 끌기가 끝나기 전에 돌아오므로 누름만으로는 알리지 않는다.
        window.MouseDown(new Point(100, 50), MouseButton.Left);
        Assert.Equal(0, raised);
        // OS가 창을 옮길 때마다 알린다 (화면 없는 창은 움직이지 않으므로 위치를 직접 바꾼다)
        window.Position = new PixelPoint(300, 200);
        Assert.Equal(1, raised);
        // 크기 조절이 아니므로 그 뒤 포인터 움직임은 크기를 바꾸지 않는다
        window.MouseMove(new Point(150, 70));
        window.MouseUp(new Point(150, 70), MouseButton.Left);

        Assert.Equal(1, raised);
        Assert.Equal(200, window.Width, 6);
        Assert.Equal(100, window.Height, 6);
    }

    [AvaloniaFact]
    public void Edge_shows_the_resize_cursor_in_edit_mode()
    {
        var window = Create(200, 100);
        window.ShowImage(Png());
        window.Show();

        window.MouseMove(new Point(198, 50));
        Assert.Null(window.Cursor);

        window.SetEditMode(true, Colors.Red);
        window.MouseMove(new Point(198, 50));
        Assert.Equal(StandardCursorType.RightSide, window.EdgeCursor);
        Assert.NotNull(window.Cursor);

        window.MouseMove(new Point(100, 50));
        Assert.Null(window.EdgeCursor);
        Assert.Null(window.Cursor);

        window.MouseMove(new Point(2, 2));
        Assert.Equal(StandardCursorType.TopLeftCorner, window.EdgeCursor);

        window.SetEditMode(false, Colors.Red);
        Assert.Null(window.Cursor);
        Dispatcher.UIThread.RunJobs();
    }
}
