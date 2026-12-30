using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using MoniMS.App.Imaging;
using MoniMS.Core.Desktop;
using SkiaSharp;

namespace MoniMS.App.Tests;

/// <summary>사진/GIF 불러오기. Bitmap에 Skia가 필요해서 [AvaloniaFact]로 돌린다. 대체 디코더는 기본적으로 항상 null인 가짜.</summary>
public sealed class ImageLoaderTests : IDisposable
{
    private readonly TestImages _images = new();
    private readonly FakeFallbackDecoder _fallback = new();
    private readonly ListLogger<ImageLoader> _log = new();
    private readonly ImageLoader _loader;

    public ImageLoaderTests() => _loader = new ImageLoader(_fallback, _log);

    public void Dispose() => _images.Dispose();

    private static (byte B, byte G, byte R, byte A) Pixel(Bitmap bitmap, int x, int y)
    {
        var buffer = new byte[4];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(x, y, 1, 1), handle.AddrOfPinnedObject(), 4, 4);
        }
        finally
        {
            handle.Free();
        }
        return (buffer[0], buffer[1], buffer[2], buffer[3]);
    }

    private static bool IsRed((byte B, byte G, byte R, byte A) p) => p is { R: > 200, G: < 60, B: < 60, A: 255 };
    private static bool IsGreen((byte B, byte G, byte R, byte A) p) => p is { R: < 60, G: > 200, B: < 60, A: 255 };
    private static bool IsBlue((byte B, byte G, byte R, byte A) p) => p is { R: < 60, G: < 60, B: > 200, A: 255 };

    private static PixelSize Size(Bitmap bitmap) => bitmap.PixelSize;

    [AvaloniaFact]
    public void Png_loads_as_a_single_frame()
    {
        var path = _images.Png(30, 20, SKColors.Blue);

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Single(image.Frames);
        Assert.False(image.IsAnimated);
        Assert.Equal(1.5, image.AspectRatio, 3);
        Assert.Equal(new PixelSize(30, 20), Size(image.First));
        Assert.True(IsBlue(Pixel(image.First, 5, 5)));
        Assert.Equal((30, 20), _loader.ReadSize(path));
    }

    [AvaloniaFact]
    public void Jpeg_orientation_6_swaps_size_and_rotates()
    {
        var path = _images.Jpeg(40, 20, 6);

        Assert.Equal((20, 40), _loader.ReadSize(path));
        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(new PixelSize(20, 40), Size(image.First));
        Assert.True(IsRed(Pixel(image.First, 19, 0))); // 왼쪽 위가 시계 방향으로 돌아 오른쪽 위로
        Assert.False(IsRed(Pixel(image.First, 0, 0)));
    }

    [AvaloniaFact]
    public void Orientation_2_mirrors()
    {
        var path = _images.Jpeg(40, 20, 2);

        Assert.Equal((40, 20), _loader.ReadSize(path));
        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(new PixelSize(40, 20), Size(image.First));
        Assert.True(IsRed(Pixel(image.First, 39, 0)));
        Assert.False(IsRed(Pixel(image.First, 0, 0)));
    }

    /// <summary>40×20 원본의 왼쪽 위 빨간 픽셀이 회전값마다 가야 할 자리.</summary>
    [AvaloniaTheory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 39, 0)]
    [InlineData(3, 39, 19)]
    [InlineData(4, 0, 19)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 19, 0)]
    [InlineData(7, 19, 39)]
    [InlineData(8, 0, 39)]
    public void Every_orientation_moves_the_corner_pixel(int orientation, int x, int y)
    {
        using var image = _loader.Load(_images.Jpeg(40, 20, orientation));

        Assert.NotNull(image);
        Assert.Equal(orientation >= 5 ? new PixelSize(20, 40) : new PixelSize(40, 20), Size(image.First));
        Assert.True(IsRed(Pixel(image.First, x, y)));
    }

    [AvaloniaFact]
    public void Large_photo_is_limited_to_2048()
    {
        var path = _images.Jpeg(4000, 1000, 1);

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(new PixelSize(2048, 512), Size(image.First));
        Assert.Equal((4000, 1000), _loader.ReadSize(path)); // 크기 읽기는 원본 크기
    }

    [AvaloniaFact]
    public void Gif_frames_are_composited_over_the_previous_one()
    {
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 2, 4, 1));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.True(image.IsAnimated);
        Assert.Equal(2, image.Frames.Count);
        Assert.True(IsRed(Pixel(image.Frames[0], 0, 0)));
        Assert.True(IsGreen(Pixel(image.Frames[1], 0, 0)));
        Assert.True(IsRed(Pixel(image.Frames[1], 3, 0))); // 프레임2가 덮지 않은 곳은 프레임1 그대로
    }

    [AvaloniaFact]
    public void Gif_disposal_2_clears_the_area()
    {
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0, Disposal: 2), new GifFrame(0, 0, 1, 1, 1));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.True(IsGreen(Pixel(image.Frames[1], 0, 0)));
        Assert.Equal(0, Pixel(image.Frames[1], 3, 3).A);
    }

    [AvaloniaFact]
    public void Gif_disposal_3_restores_the_previous_canvas()
    {
        var path = _images.Gif(4, 4,
            new GifFrame(0, 0, 4, 4, 0),
            new GifFrame(0, 0, 2, 2, 1, Disposal: 3),
            new GifFrame(3, 3, 1, 1, 2));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(3, image.Frames.Count);
        Assert.True(IsGreen(Pixel(image.Frames[1], 0, 0)));
        Assert.True(IsRed(Pixel(image.Frames[2], 0, 0))); // 프레임2를 그리기 전 상태로 돌아감
        Assert.True(IsBlue(Pixel(image.Frames[2], 3, 3)));
    }

    [AvaloniaFact]
    public void Gif_transparent_pixels_show_the_frame_below()
    {
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 4, 4, 3));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.True(IsRed(Pixel(image.Frames[1], 1, 1)));
    }

    [AvaloniaFact]
    public void Gif_short_delays_become_100ms()
    {
        var path = _images.Gif(2, 2,
            new GifFrame(0, 0, 2, 2, 0, DelayCs: 0),
            new GifFrame(0, 0, 2, 2, 1, DelayCs: 1),
            new GifFrame(0, 0, 2, 2, 2, DelayCs: 5));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(
            [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(50)],
            image.Delays);
    }

    [AvaloniaFact]
    public void Single_frame_gif_is_a_still()
    {
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 2));

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.False(image.IsAnimated);
        Assert.Single(image.Frames);
        Assert.True(IsBlue(Pixel(image.First, 0, 0)));
    }

    [AvaloniaFact]
    public void Gif_with_more_than_1000_frames_keeps_1000()
    {
        var frames = Enumerable.Range(0, 1001).Select(i => new GifFrame(0, 0, 1, 1, i % 3)).ToArray();
        var path = _images.Gif(1, 1, frames);

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(1000, image.Frames.Count);
        Assert.Equal(1000, image.Delays.Count);
    }

    [AvaloniaFact]
    public void Huge_gif_is_scaled_to_the_160MB_budget()
    {
        // 메모리 예산은 논리 화면 크기 × 프레임 수로 정해지므로, 파일이 작도록 프레임은 1×1로 한다
        var frames = Enumerable.Range(0, 20).Select(i => new GifFrame(i, i, 1, 1, i % 3)).ToArray();
        var path = _images.Gif(2000, 2000, frames);

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(20, image.Frames.Count);
        var bytes = image.Frames.Sum(f => (long)f.PixelSize.Width * f.PixelSize.Height * 4);
        Assert.True(bytes <= 160L * 1024 * 1024, $"{bytes} bytes");
        Assert.True(image.First.PixelSize.Width > 1000); // 예산만큼만 줄인다
        Assert.Equal(image.First.PixelSize.Width, image.First.PixelSize.Height);
    }

    [AvaloniaFact]
    public void Gif_ReadSize_uses_the_logical_screen()
    {
        var path = _images.Gif(10, 8, new GifFrame(0, 0, 2, 2, 0));

        Assert.Equal((10, 8), _loader.ReadSize(path));
    }

    [AvaloniaFact]
    public void Broken_or_empty_files_return_null_and_log()
    {
        string[] files =
        [
            _images.Write("empty.png", []),
            _images.Write("broken.gif", [.. "GIF89a"u8.ToArray(), 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]),
            _images.Write("notes.png", "not an image"u8.ToArray()),
        ];

        foreach (var file in files)
        {
            var before = _log.Warnings;

            Assert.Null(_loader.Load(file));
            Assert.Null(_loader.ReadSize(file));
            Assert.Null(_loader.LoadThumbnail(file, 100));

            Assert.Equal(before + 3, _log.Warnings);
            Assert.Contains(_log.Entries, e => e.Message.Contains(file, StringComparison.Ordinal));
        }
    }

    [AvaloniaFact]
    public void Missing_file_returns_null()
    {
        var path = Path.Combine(_images.Directory, "nope.png");

        Assert.Null(_loader.Load(path));
        Assert.Null(_loader.ReadSize(path));
        Assert.Null(_loader.LoadThumbnail(path, 100));
    }

    [AvaloniaFact]
    public void Unknown_format_asks_the_fallback()
    {
        var path = _images.Tiff(5, 4, SKColors.Red);
        // 미리 곱한 BGRA 빨강 3×2
        var red = Enumerable.Repeat<byte[]>([0, 0, 255, 255], 6).SelectMany(p => p).ToArray();
        _fallback.Result = new DecodedPixels(3, 2, red);

        using var image = _loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(new PixelSize(3, 2), Size(image.First));
        Assert.True(IsRed(Pixel(image.First, 2, 1)));
        Assert.Equal(2048, _fallback.Calls[^1]);

        using var thumbnail = _loader.LoadThumbnail(path, 480);
        Assert.NotNull(thumbnail);
        Assert.Equal(480, _fallback.Calls[^1]);

        Assert.Equal((3, 2), _loader.ReadSize(path));
    }

    [AvaloniaFact]
    public void Failing_fallback_returns_null()
    {
        var path = _images.Tiff(5, 4, SKColors.Red);

        Assert.Null(_loader.Load(path)); // 대체 디코더도 못 읽음 (null)
        _fallback.Throw = true;
        Assert.Null(_loader.Load(path)); // 약속을 어기고 예외를 던져도 null
        _fallback.Throw = false;
        _fallback.Result = new DecodedPixels(3, 2, new byte[5]); // 픽셀 수가 모자람
        Assert.Null(_loader.Load(path));

        Assert.Equal(3, _log.Warnings);
    }

    [AvaloniaFact]
    public void ScaleFrames_returns_the_same_image_at_the_same_size()
    {
        using var image = _loader.Load(_images.Png(30, 20, SKColors.Blue));
        Assert.NotNull(image);

        Assert.Same(image, ImageLoader.ScaleFrames(image, 30, 20));
        Assert.Same(image, ImageLoader.ScaleFrames(image, 31, 19)); // ±1 px은 그대로
    }

    [AvaloniaFact]
    public void ScaleFrames_resizes_every_frame()
    {
        using var image = _loader.Load(_images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 4, 4, 1)));
        Assert.NotNull(image);

        using var scaled = ImageLoader.ScaleFrames(image, 8, 6);

        Assert.NotNull(scaled);
        Assert.NotSame(image, scaled);
        Assert.All(scaled.Frames, f => Assert.Equal(new PixelSize(8, 6), f.PixelSize));
        Assert.Equal(image.Delays, scaled.Delays);
        Assert.True(IsGreen(Pixel(scaled.Frames[1], 4, 3)));
    }

    [AvaloniaFact]
    public void ScaleFrames_returns_null_over_the_128MB_budget()
    {
        using var image = _loader.Load(_images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 4, 4, 1)));
        Assert.NotNull(image);

        Assert.Null(ImageLoader.ScaleFrames(image, 6000, 3000)); // 6000×3000×4×2 = 144 MB
        Assert.Null(ImageLoader.ScaleFrames(image, 0, 10));
    }

    [AvaloniaFact]
    public void Thumbnail_is_rotated_and_limited()
    {
        var path = _images.Jpeg(40, 20, 6);

        using var thumbnail = _loader.LoadThumbnail(path, 10);

        Assert.NotNull(thumbnail);
        Assert.Equal(new PixelSize(5, 10), thumbnail.PixelSize);
    }

    [AvaloniaFact]
    public void Thumbnail_of_a_gif_is_the_first_frame()
    {
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 2), new GifFrame(0, 0, 4, 4, 1));

        using var thumbnail = _loader.LoadThumbnail(path, 100);

        Assert.NotNull(thumbnail);
        Assert.True(IsBlue(Pixel(thumbnail, 0, 0)));
    }

    [AvaloniaFact]
    public void Png_over_the_pixel_cap_is_refused()
    {
        var loader = new ImageLoader(_fallback, _log) { MaxDecodePixels = 1_000_000 };
        var path = _images.Png(1200, 1000, SKColors.Blue);

        Assert.Null(loader.Load(path));
        Assert.Null(loader.LoadThumbnail(path, 640));

        // 사유는 한 번씩만 남고, 대체 디코더로 넘기지 않는다
        Assert.Equal(2, _log.Warnings);
        Assert.All(_log.Entries, e => Assert.Contains("image too large (1200x1000)", e.Message, StringComparison.Ordinal));
        Assert.Empty(_fallback.Calls);
    }

    [AvaloniaFact]
    public void Animated_gif_over_the_pixel_cap_is_refused()
    {
        // GIF는 합성용 캔버스를 논리 화면 크기 그대로 만들어서, 화면이 아주 크면 메모리를 잡기 전에 거절한다
        var loader = new ImageLoader(_fallback, _log) { MaxDecodePixels = 15 };
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 1, 1, 1));

        Assert.Null(loader.Load(path));
        Assert.Equal(1, _log.Warnings);
        Assert.Contains("image too large (4x4)", _log.Entries.Single().Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Animated_gif_at_the_pixel_cap_loads()
    {
        var loader = new ImageLoader(_fallback, _log) { MaxDecodePixels = 16 };
        var path = _images.Gif(4, 4, new GifFrame(0, 0, 4, 4, 0), new GifFrame(0, 0, 1, 1, 1));

        using var image = loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(2, image.Frames.Count);
    }

    [AvaloniaFact]
    public void Png_under_the_cap_loads()
    {
        var loader = new ImageLoader(_fallback, _log) { MaxDecodePixels = 1_000_000 };
        var path = _images.Png(1000, 1000, SKColors.Blue);

        using var image = loader.Load(path);
        using var thumbnail = loader.LoadThumbnail(path, 640);

        Assert.NotNull(image);
        Assert.NotNull(thumbnail);
        Assert.Equal(0, _log.Warnings);
    }

    [AvaloniaFact]
    public void Jpeg_over_the_cap_loads_by_decoding_smaller()
    {
        var loader = new ImageLoader(_fallback, _log) { MaxDecodePixels = 5_000_000 };
        var path = _images.Jpeg(2400, 2400, 1);

        using var image = loader.Load(path);

        Assert.NotNull(image);
        Assert.Equal(new PixelSize(2048, 2048), Size(image.First));
    }

    [AvaloniaFact]
    public async Task File_is_not_locked_after_loading()
    {
        var path = _images.Png(30, 20, SKColors.Blue);

        using var image = await _loader.LoadAsync(path);

        Assert.NotNull(image);
        File.Delete(path);
        Assert.False(File.Exists(path));
    }
}
