using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Desktop;
using SkiaSharp;

namespace MoniMS.App.Imaging;

/// <summary>
/// 사진/GIF 불러오기 (WPF ImageLoader와 같은 규칙). 파일은 메모리로 읽어서 잠그지 않고, 실패하면 null과 경고 로그.
/// - 사진: SkiaSharp로 디코딩. 휴대폰 사진의 회전 정보(EXIF)를 반영하고, 너무 크면 줄인다.
/// - GIF: 프레임마다 앞 프레임 위에 합성한 완성 프레임을 미리 만든다. 전체 크기가 메모리 예산을 넘으면 그만큼 줄인다.
/// - SkiaSharp가 못 읽는 형식(Windows의 TIFF 등)은 OS의 대체 디코더에 맡긴다.
/// </summary>
public sealed class ImageLoader(IFallbackImageDecoder fallback, ILogger<ImageLoader> logger)
{
    private const int MaxSide = 2048;
    private const int MaxFrames = 1000;
    private const long AnimationBudgetBytes = 160L * 1024 * 1024;
    private const long ScaledBudgetBytes = 128L * 1024 * 1024;

    /// <summary>브라우저와 같은 규칙: 지연이 0~10ms로 적힌 GIF는 100ms로 재생.</summary>
    private static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>줄일 때 쓰는 고품질 샘플링.</summary>
    private static readonly SKSamplingOptions HighQuality = new(SKCubicResampler.Mitchell);

    private static readonly Vector Dpi = new(96, 96);

    /// <summary>한 번에 디코딩할 수 있는 최대 화소 수. 넘으면 픽셀을 만들기 전에 거절한다.</summary>
    internal long MaxDecodePixels { get; init; } = 100_000_000;

    /// <summary>
    /// 화면에 보일 크기(픽셀, 회전 반영). 머리말만 읽어서 빠르다. GIF는 논리 화면 크기. 이미지가 아니면 null.
    /// </summary>
    public (int Width, int Height)? ReadSize(string path)
    {
        try
        {
            using (var file = File.OpenRead(path))
            using (var codec = SKCodec.Create(new SKManagedStream(file, disposeManagedStream: false)))
            {
                if (codec is not null)
                {
                    var (w, h) = (codec.Info.Width, codec.Info.Height);
                    // 머리말은 읽혀도 프레임이 하나도 없는 GIF는 깨진 파일
                    if (w <= 0 || h <= 0 || (codec.EncodedFormat == SKEncodedImageFormat.Gif && codec.FrameCount == 0))
                        return Fail<(int Width, int Height)?>(path, "damaged file");
                    return codec.EncodedOrigin >= SKEncodedOrigin.LeftTop ? (h, w) : (w, h);
                }
            }
            // SkiaSharp가 못 읽는 형식: 대체 디코더에는 머리말만 읽는 방법이 없어서 줄여서 디코딩해 본다
            if (Validate(fallback.Decode(File.ReadAllBytes(path), MaxSide)) is { } pixels)
                return (pixels.Width, pixels.Height);
            return Fail<(int Width, int Height)?>(path, "unsupported or damaged file");
        }
        catch (Exception ex)
        {
            return Fail<(int Width, int Height)?>(path, ex.GetType().Name);
        }
    }

    /// <summary>백그라운드에서 불러온다. 실패하면 null.</summary>
    public Task<LoadedImage?> LoadAsync(string path) => Task.Run(() => Load(path));

    public LoadedImage? Load(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is not null && codec.FrameCount > 1)
                return LoadAnimation(codec, out var animationFailure) ?? Fail<LoadedImage>(path, animationFailure);
            var failure = "unsupported or damaged file";
            var still = codec is null ? FromFallback(bytes, MaxSide) : DecodeStill(codec, MaxSide, out failure);
            return still is null ? Fail<LoadedImage>(path, failure) : new LoadedImage([still], [TimeSpan.Zero]);
        }
        catch (Exception ex)
        {
            return Fail<LoadedImage>(path, ex.GetType().Name);
        }
    }

    /// <summary>미리보기용 작은 이미지 (GIF는 첫 프레임, 회전 반영). 실패하면 null.</summary>
    public Bitmap? LoadThumbnail(string path, int maxSide)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            var failure = "unsupported or damaged file";
            var still = codec is null ? FromFallback(bytes, maxSide) : DecodeStill(codec, maxSide, out failure);
            return still ?? Fail<Bitmap>(path, failure);
        }
        catch (Exception ex)
        {
            return Fail<Bitmap>(path, ex.GetType().Name);
        }
    }

    /// <summary>
    /// 애니메이션 프레임을 화면에 그릴 픽셀 크기로 미리 맞춘다. 렌더링 때 프레임마다 보간하는 비용이
    /// (소프트웨어 렌더링에서) 대부분이라, 한 번 맞춰 두면 GIF 재생 CPU가 크게 준다.
    /// 메모리가 너무 많이 들면(작은 GIF를 크게 늘릴 때) null → 원래 프레임을 실시간 보간.
    /// 크기가 ±1 px 안이면 image를 그대로 돌려준다. 새로 만든 경우 원본과 결과는 각자 Dispose한다.
    /// </summary>
    public static LoadedImage? ScaleFrames(LoadedImage image, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 * image.Frames.Count > ScaledBudgetBytes)
            return null;
        var first = image.First.PixelSize;
        if (Math.Abs(first.Width - width) <= 1 && Math.Abs(first.Height - height) <= 1)
            return image;
        var frames = new List<Bitmap>(image.Frames.Count);
        try
        {
            foreach (var frame in image.Frames)
                frames.Add(frame.CreateScaledBitmap(new PixelSize(width, height), BitmapInterpolationMode.HighQuality));
        }
        catch
        {
            frames.ForEach(f => f.Dispose());
            throw;
        }
        return image with { Frames = frames };
    }

    private T? Fail<T>(string path, string reason)
    {
        logger.LogWarning("Could not load image {Path} ({Reason})", path, reason);
        return default;
    }

    // ---------------- 정지 이미지 ----------------

    /// <summary>
    /// 첫 프레임을 디코딩해서 최대 변 maxSide 이하로 줄이고 EXIF 회전을 반영한다.
    /// 실패하면 null이고 failure에 로그에 남길 사유가 들어간다.
    /// </summary>
    private Bitmap? DecodeStill(SKCodec codec, int maxSide, out string failure)
    {
        failure = "damaged file";
        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (width <= 0 || height <= 0)
            return null;

        var target = new SKSizeI(width, height);
        var longest = Math.Max(width, height);
        if (longest > maxSide)
        {
            // JPEG 등은 디코딩할 때 1/8 단위로 줄일 수 있다 (훨씬 빠르고 메모리도 적다). 못 하면 원래 크기가 나온다.
            // JPEG은 비율을 내림해서 maxSide보다 작아질 수 있으므로 1/8 단위로 올린 비율도 해 본다.
            // maxSide 이상인 크기로 디코딩한 뒤 아래 Fit이 정확히 maxSide로 줄인다.
            var desired = (float)maxSide / longest;
            foreach (var scale in (ReadOnlySpan<float>)[desired, MathF.Ceiling(desired * 8) / 8])
            {
                var scaled = codec.GetScaledDimensions(scale);
                if (Math.Max(scaled.Width, scaled.Height) >= maxSide && scaled.Width <= width && scaled.Height <= height)
                {
                    target = scaled;
                    break;
                }
            }
        }

        // 디코딩할 때 못 줄이는 형식(PNG 등)은 원래 크기 그대로라 너무 크면 메모리를 잡기 전에 거절한다
        if ((long)target.Width * target.Height > MaxDecodePixels)
        {
            failure = $"image too large ({target.Width}x{target.Height})";
            return null;
        }

        var info = new SKImageInfo(target.Width, target.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var decoded = new SKBitmap(info);
        try
        {
            decoded.Erase(SKColors.Transparent);
            var result = codec.GetPixels(info, decoded.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                return null;
            decoded = Swap(decoded, Fit(decoded, maxSide));
            decoded = Swap(decoded, Orient(decoded, codec.EncodedOrigin));
            return ToAvalonia(decoded);
        }
        finally
        {
            decoded.Dispose();
        }
    }

    /// <summary>next가 old와 다르면 old를 해제하고 next를 돌려준다.</summary>
    private static SKBitmap Swap(SKBitmap old, SKBitmap next)
    {
        if (!ReferenceEquals(old, next))
            old.Dispose();
        return next;
    }

    /// <summary>최대 변이 maxSide를 넘으면 비율을 지켜 고품질로 줄인 새 비트맵. 아니면 source 그대로.</summary>
    private static SKBitmap Fit(SKBitmap source, int maxSide)
    {
        var longest = Math.Max(source.Width, source.Height);
        if (longest <= maxSide)
            return source;
        var scale = (double)maxSide / longest;
        return Resize(source, Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
    }

    private static SKBitmap Resize(SKBitmap source, int width, int height)
    {
        var resized = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (!source.ScalePixels(resized, HighQuality))
        {
            resized.Dispose();
            throw new InvalidOperationException("Scaling the image failed");
        }
        return resized;
    }

    /// <summary>EXIF 회전값(1~8)대로 돌리거나 뒤집은 새 비트맵. 1이면 source 그대로.</summary>
    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        float sw = source.Width, sh = source.Height;
        // 원본 좌표 (x, y)를 화면 좌표로 옮기는 행렬. 5~8은 가로세로가 바뀐다.
        SKMatrix? matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, sw, 0, 1, 0, 0, 0, 1),      // 2: 좌우 뒤집기
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, sw, 0, -1, sh, 0, 0, 1), // 3: 180도
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, sh, 0, 0, 1),    // 4: 상하 뒤집기
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),         // 5: 대각선 뒤집기
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, sh, 1, 0, 0, 0, 0, 1),      // 6: 시계 방향 90도
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, sh, -1, 0, sw, 0, 0, 1), // 7: 반대 대각선 뒤집기
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, sw, 0, 0, 1),    // 8: 시계 방향 270도
            _ => null,
        };
        if (matrix is null)
            return source;
        var swap = origin >= SKEncodedOrigin.LeftTop;
        var result = new SKBitmap(new SKImageInfo(swap ? source.Height : source.Width, swap ? source.Width : source.Height,
            SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(matrix.Value);
        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return result;
    }

    /// <summary>Avalonia 비트맵으로 복사한다 (Bgra8888, 미리 곱한 알파).</summary>
    private static Bitmap ToAvalonia(SKBitmap bitmap) =>
        new(PixelFormat.Bgra8888, AlphaFormat.Premul, bitmap.GetPixels(), new PixelSize(bitmap.Width, bitmap.Height), Dpi, bitmap.RowBytes);

    // ---------------- 대체 디코더 ----------------

    private Bitmap? FromFallback(byte[] bytes, int maxSide)
    {
        if (Validate(fallback.Decode(bytes, maxSide)) is not { } pixels)
            return null;
        var handle = GCHandle.Alloc(pixels.Bgra, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                new PixelSize(pixels.Width, pixels.Height), Dpi, pixels.Width * 4);
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>크기와 픽셀 수가 맞지 않는 결과는 버린다.</summary>
    private static DecodedPixels? Validate(DecodedPixels? pixels) =>
        pixels is { Width: > 0, Height: > 0 } && pixels.Bgra.LongLength >= (long)pixels.Width * pixels.Height * 4 ? pixels : null;

    // ---------------- GIF ----------------

    /// <summary>
    /// 여러 프레임 이미지(GIF). 프레임마다 FrameInfo.RequiredFrame(그 위에 그려야 하는 앞 프레임)의 합성 결과를 복사하고
    /// 그 위에 그린다. 위치·투명색·disposal은 SkiaSharp가 처리한다. 뒤 프레임이 RequiredFrame으로 가리키는 프레임의
    /// 전체 크기 캔버스만 보관하고 나머지는 바로 버린다. 프레임이 깨지면 그 앞까지만 쓴다. 하나도 없으면 null이고
    /// failure에 로그에 남길 사유가 들어간다.
    /// </summary>
    private LoadedImage? LoadAnimation(SKCodec codec, out string failure)
    {
        failure = "damaged file";
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        var infos = codec.FrameInfo;
        var count = Math.Min(infos.Length, MaxFrames);
        if (w <= 0 || h <= 0 || count == 0)
            return null;
        // 합성용 캔버스는 논리 화면 크기 그대로라(GIF는 최대 65535x65535) 너무 크면 메모리를 잡기 전에 거절한다
        if ((long)w * h > MaxDecodePixels)
        {
            failure = $"image too large ({w}x{h})";
            return null;
        }

        var scale = Math.Min(1.0, Math.Min(
            Math.Sqrt(AnimationBudgetBytes / ((double)w * h * 4 * count)),
            (double)MaxSide / Math.Max(w, h)));
        // 내림해서 예산을 넘지 않게 한다
        var (outWidth, outHeight) = scale < 0.999 ? (Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale))) : (w, h);

        // 프레임 i의 캔버스를 마지막으로 RequiredFrame으로 쓰는 프레임 (-1이면 보관하지 않음)
        var lastUse = new int[count];
        Array.Fill(lastUse, -1);
        for (var i = 0; i < count; i++)
        {
            var required = infos[i].RequiredFrame;
            if (required >= 0 && required < i)
                lastUse[required] = i;
        }

        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        var kept = new Dictionary<int, SKBitmap>();
        var frames = new List<Bitmap>(count);
        var delays = new List<TimeSpan>(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var required = infos[i].RequiredFrame;
                SKBitmap? canvas;
                int prior;
                if (required >= 0 && kept.TryGetValue(required, out var previous))
                {
                    canvas = previous.Copy();
                    prior = required;
                }
                else
                {
                    // 앞 프레임이 필요 없거나(-1) 보관하지 않았으면 SkiaSharp가 알아서 처음부터 그린다
                    canvas = new SKBitmap(info);
                    canvas.Erase(SKColors.Transparent);
                    prior = -1;
                }
                try
                {
                    var result = codec.GetPixels(info, canvas.GetPixels(), new SKCodecOptions(i, prior));
                    if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                        break;
                    frames.Add(Snapshot(canvas, outWidth, outHeight));
                    delays.Add(infos[i].Duration <= 10 ? DefaultDelay : TimeSpan.FromMilliseconds(infos[i].Duration));
                    if (lastUse[i] > i)
                    {
                        kept[i] = canvas;
                        canvas = null;
                    }
                }
                finally
                {
                    canvas?.Dispose();
                }
                // 더 쓰이지 않는 캔버스는 버린다
                if (required >= 0 && lastUse[required] == i && kept.Remove(required, out var done))
                    done.Dispose();
            }
        }
        catch
        {
            frames.ForEach(f => f.Dispose());
            throw;
        }
        finally
        {
            foreach (var canvas in kept.Values)
                canvas.Dispose();
        }
        return frames.Count == 0 ? null : new LoadedImage(frames, delays);
    }

    private static Bitmap Snapshot(SKBitmap canvas, int width, int height)
    {
        if (canvas.Width == width && canvas.Height == height)
            return ToAvalonia(canvas);
        using var scaled = Resize(canvas, width, height);
        return ToAvalonia(scaled);
    }
}
