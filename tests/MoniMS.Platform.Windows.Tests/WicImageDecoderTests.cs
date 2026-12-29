using System.Buffers.Binary;
using MoniMS.Platform.Windows.Imaging;

namespace MoniMS.Platform.Windows.Tests;

/// <summary>WIC로 TIFF 읽기. 테스트 이미지는 메모리에서 만든다.</summary>
public class WicImageDecoderTests
{
    private readonly WicImageDecoder _decoder = new();

    [Fact]
    public void Tiff_decodes_to_premultiplied_bgra()
    {
        var pixels = _decoder.Decode(Tiff(3, 2, 255, 0, 0, 1), 2048);

        Assert.NotNull(pixels);
        Assert.Equal(3, pixels.Width);
        Assert.Equal(2, pixels.Height);
        Assert.Equal(3 * 2 * 4, pixels.Bgra.Length);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels.Bgra[..4]);
    }

    [Fact]
    public void Tiff_orientation_is_applied()
    {
        // 파랑 바탕에 왼쪽 위 픽셀만 빨강
        var tiff = Tiff(3, 2, 0, 0, 255, 6);
        tiff[^(3 * 2 * 3)] = 255;
        tiff[^(3 * 2 * 3 - 2)] = 0;

        var pixels = _decoder.Decode(tiff, 2048);

        Assert.NotNull(pixels);
        Assert.Equal(2, pixels.Width);
        Assert.Equal(3, pixels.Height);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, pixels.Bgra[4..8]); // 시계 방향 90도: 오른쪽 위 (1, 0)
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, pixels.Bgra[..4]);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, pixels.Bgra[^4..]);
    }

    /// <summary>3×2 원본의 왼쪽 위 빨간 픽셀이 회전값마다 가야 할 자리.</summary>
    [Theory]
    [InlineData(2, 2, 0)]
    [InlineData(3, 2, 1)]
    [InlineData(4, 0, 1)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 1, 0)]
    [InlineData(7, 1, 2)]
    [InlineData(8, 0, 2)]
    public void Every_orientation_moves_the_corner_pixel(int orientation, int x, int y)
    {
        var tiff = Tiff(3, 2, 0, 0, 255, orientation);
        tiff[^(3 * 2 * 3)] = 255;
        tiff[^(3 * 2 * 3 - 2)] = 0;

        var pixels = _decoder.Decode(tiff, 2048);

        Assert.NotNull(pixels);
        var red = Enumerable.Range(0, pixels.Width * pixels.Height).Single(i => pixels.Bgra[i * 4 + 2] == 255);
        Assert.Equal((x, y), (red % pixels.Width, red / pixels.Width));
    }

    [Fact]
    public void Large_tiff_is_limited_to_maxSide()
    {
        var pixels = _decoder.Decode(Tiff(400, 100, 0, 255, 0, 1), 200);

        Assert.NotNull(pixels);
        Assert.Equal(200, pixels.Width);
        Assert.Equal(50, pixels.Height);
        Assert.Equal(200 * 50 * 4, pixels.Bgra.Length);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, pixels.Bgra[(25 * 200 * 4)..(25 * 200 * 4 + 4)]);
    }

    [Fact]
    public void Garbage_returns_null()
    {
        Assert.Null(_decoder.Decode([], 2048));
        Assert.Null(_decoder.Decode("not an image"u8.ToArray(), 2048));
        Assert.Null(_decoder.Decode(Tiff(3, 2, 255, 0, 0, 1)[..40], 2048)); // 잘린 파일
        Assert.Null(_decoder.Decode(Tiff(3, 2, 255, 0, 0, 1), 0));
    }

    /// <summary>압축 없는 RGB 스트립 하나짜리 리틀엔디언 TIFF (Avalonia 테스트의 TestImages.TiffBytes와 같다).</summary>
    private static byte[] Tiff(int w, int h, byte r, byte g, byte b, int orientation)
    {
        const int entryCount = 13;
        const int ifdOffset = 8;
        const int bitsOffset = ifdOffset + 2 + entryCount * 12 + 4; // IFD 뒤에 BitsPerSample, 해상도
        const int xResOffset = bitsOffset + 6;
        const int yResOffset = xResOffset + 8;
        const int pixelOffset = yResOffset + 8;
        var pixelBytes = w * h * 3;
        var o = new byte[pixelOffset + pixelBytes];
        "II"u8.CopyTo(o);
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(4), ifdOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(ifdOffset), entryCount);
        var p = ifdOffset + 2;
        void Entry(int tag, int type, int count, int value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(p), (ushort)tag);
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(p + 2), (ushort)type);
            BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(p + 4), (uint)count);
            if (type == 3 && count == 1)
                BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(p + 8), (ushort)value);
            else
                BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(p + 8), (uint)value);
            p += 12;
        }
        Entry(256, 4, 1, w); // ImageWidth
        Entry(257, 4, 1, h); // ImageLength
        Entry(258, 3, 3, bitsOffset); // BitsPerSample 8,8,8
        Entry(259, 3, 1, 1); // 압축 없음
        Entry(262, 3, 1, 2); // RGB
        Entry(273, 4, 1, pixelOffset); // StripOffsets
        Entry(274, 3, 1, orientation); // Orientation
        Entry(277, 3, 1, 3); // SamplesPerPixel
        Entry(278, 4, 1, h); // RowsPerStrip
        Entry(279, 4, 1, pixelBytes); // StripByteCounts
        Entry(282, 5, 1, xResOffset); // XResolution
        Entry(283, 5, 1, yResOffset); // YResolution
        Entry(296, 3, 1, 2); // 인치 단위
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(o.AsSpan(bitsOffset + i * 2), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(xResOffset), 96);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(xResOffset + 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(yResOffset), 96);
        BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(yResOffset + 4), 1);
        for (var i = 0; i < w * h; i++)
        {
            o[pixelOffset + i * 3] = r;
            o[pixelOffset + i * 3 + 1] = g;
            o[pixelOffset + i * 3 + 2] = b;
        }
        return o;
    }
}
