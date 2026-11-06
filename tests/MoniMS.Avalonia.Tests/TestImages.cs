using System.Buffers.Binary;
using SkiaSharp;

namespace MoniMS.Avalonia.Tests;

/// <summary>GIF 프레임 하나. ColorIndex: 0 빨강, 1 초록, 2 파랑, 3 투명. DelayCs는 1/100초. Disposal은 GIF 값(0~3).</summary>
internal sealed record GifFrame(int Left, int Top, int Width, int Height, int ColorIndex, int DelayCs = 10, int Disposal = 1);

/// <summary>테스트용 이미지 파일을 임시 폴더에 만든다. 끝나면 Dispose가 폴더를 지운다.</summary>
internal sealed class TestImages : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "moniMS-img-" + Guid.NewGuid().ToString("N"));

    public TestImages() => System.IO.Directory.CreateDirectory(Directory);

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    public string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(Directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>한 가지 색으로 칠한 PNG.</summary>
    public string Png(int w, int h, SKColor color, string name = "image.png")
    {
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("PNG encoding failed");
        return Write(name, data.ToArray());
    }

    /// <summary>
    /// 흰 바탕에 왼쪽 위 픽셀만 빨간 JPEG. orientation이 1이 아니면 SOI 바로 뒤에 EXIF 회전값을 넣는다.
    /// 색이 번지지 않게 4:4:4, 품질 100으로 인코딩한다.
    /// </summary>
    public string Jpeg(int w, int h, int orientation, string name = "photo.jpg")
    {
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.White);
        bitmap.SetPixel(0, 0, SKColors.Red);
        using var pixmap = bitmap.PeekPixels() ?? throw new InvalidOperationException("no pixels");
        using var data = pixmap.Encode(new SKJpegEncoderOptions(100, SKJpegEncoderDownsample.Downsample444, SKJpegEncoderAlphaOption.Ignore))
            ?? throw new InvalidOperationException("JPEG encoding failed");
        var jpeg = data.ToArray();
        return Write(name, orientation == 1 ? jpeg : InsertExif(jpeg, orientation));
    }

    /// <summary>회전값 하나만 든 APP1 Exif 세그먼트(빅엔디언 TIFF 머리말, IFD 항목 1개)를 SOI 뒤에 넣는다.</summary>
    private static byte[] InsertExif(byte[] jpeg, int orientation)
    {
        var exif = new List<byte>();
        exif.AddRange("Exif\0\0"u8.ToArray());
        exif.AddRange([(byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08]); // TIFF 머리말, IFD는 8바이트 뒤
        exif.AddRange([0x00, 0x01]); // 항목 1개
        exif.AddRange([0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00]); // 0x0112 SHORT 1개
        exif.AddRange([0x00, 0x00, 0x00, 0x00]); // 다음 IFD 없음
        var length = exif.Count + 2;
        var segment = new List<byte> { 0xFF, 0xE1, (byte)(length >> 8), (byte)length };
        segment.AddRange(exif);
        return [.. jpeg.AsSpan(0, 2), .. segment, .. jpeg.AsSpan(2)];
    }

    /// <summary>
    /// 논리 화면 w×h인 GIF. 색표 0 빨강, 1 초록, 2 파랑, 3 투명(그래픽 제어 확장의 투명 색).
    /// LZW는 압축하지 않는다: 최소 코드 크기 2, 글자 두 개마다 clear를 넣어 코드 길이를 3비트로 고정한다.
    /// </summary>
    public string Gif(int w, int h, params GifFrame[] frames) => Write("anim-" + Guid.NewGuid().ToString("N")[..8] + ".gif", GifBytes(w, h, frames));

    public static byte[] GifBytes(int w, int h, params GifFrame[] frames)
    {
        var o = new List<byte>();
        o.AddRange("GIF89a"u8.ToArray());
        AddShort(o, w);
        AddShort(o, h);
        o.AddRange([0x91, 0x00, 0x00]); // 전역 색표 있음(4색), 배경 0, 비율 0
        o.AddRange([255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0]);
        if (frames.Length > 1)
        {
            // 무한 반복 (NETSCAPE2.0)
            o.AddRange([0x21, 0xFF, 0x0B]);
            o.AddRange("NETSCAPE2.0"u8.ToArray());
            o.AddRange([0x03, 0x01, 0x00, 0x00, 0x00]);
        }
        foreach (var f in frames)
        {
            // 그래픽 제어 확장: disposal, 투명 색 3
            o.AddRange([0x21, 0xF9, 0x04, (byte)((f.Disposal << 2) | 1)]);
            AddShort(o, f.DelayCs);
            o.AddRange([0x03, 0x00]);
            // 이미지 서술자 (지역 색표 없음)
            o.Add(0x2C);
            AddShort(o, f.Left);
            AddShort(o, f.Top);
            AddShort(o, f.Width);
            AddShort(o, f.Height);
            o.Add(0x00);
            o.Add(0x02); // LZW 최소 코드 크기
            var data = Lzw(f.Width * f.Height, f.ColorIndex);
            for (var i = 0; i < data.Length; i += 255)
            {
                var n = Math.Min(255, data.Length - i);
                o.Add((byte)n);
                o.AddRange(data.AsSpan(i, n));
            }
            o.Add(0x00);
        }
        o.Add(0x3B);
        return [.. o];
    }

    /// <summary>압축하지 않은 LZW: clear(4), 글자, 글자, clear, ... , 끝(5). 모든 코드가 3비트.</summary>
    private static byte[] Lzw(int pixels, int index)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        void Emit(int code)
        {
            buffer |= code << bits;
            bits += 3;
            while (bits >= 8)
            {
                bytes.Add((byte)buffer);
                buffer >>= 8;
                bits -= 8;
            }
        }
        for (var i = 0; i < pixels; i++)
        {
            if (i % 2 == 0)
                Emit(4);
            Emit(index);
        }
        Emit(5);
        if (bits > 0)
            bytes.Add((byte)buffer);
        return [.. bytes];
    }

    private static void AddShort(List<byte> o, int value)
    {
        o.Add((byte)value);
        o.Add((byte)(value >> 8));
    }

    /// <summary>압축 없는 RGB 스트립 하나짜리 리틀엔디언 TIFF.</summary>
    public string Tiff(int w, int h, SKColor color, int orientation = 1) =>
        Write("scan.tiff", TiffBytes(w, h, color.Red, color.Green, color.Blue, orientation));

    public static byte[] TiffBytes(int w, int h, byte r, byte g, byte b, int orientation)
    {
        // (태그, 형식, 값) — 형식 3 SHORT, 4 LONG, 5 RATIONAL(값은 따로 적는 위치)
        const int entryCount = 13;
        const int ifdOffset = 8;
        const int extraOffset = ifdOffset + 2 + entryCount * 12 + 4; // IFD 뒤에 BitsPerSample, 해상도
        const int bitsOffset = extraOffset;
        const int xResOffset = bitsOffset + 6;
        const int yResOffset = xResOffset + 8;
        const int pixelOffset = yResOffset + 8;
        var pixelBytes = w * h * 3;
        var o = new byte[pixelOffset + pixelBytes];
        var s = o.AsSpan();
        "II"u8.CopyTo(s);
        BinaryPrimitives.WriteUInt16LittleEndian(s[2..], 42);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], ifdOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(s[ifdOffset..], entryCount);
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
        BinaryPrimitives.WriteUInt32LittleEndian(s[p..], 0); // 다음 IFD 없음
        for (var i = 0; i < 3; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(s[(bitsOffset + i * 2)..], 8);
        BinaryPrimitives.WriteUInt32LittleEndian(s[xResOffset..], 96);
        BinaryPrimitives.WriteUInt32LittleEndian(s[(xResOffset + 4)..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(s[yResOffset..], 96);
        BinaryPrimitives.WriteUInt32LittleEndian(s[(yResOffset + 4)..], 1);
        for (var i = 0; i < w * h; i++)
        {
            o[pixelOffset + i * 3] = r;
            o[pixelOffset + i * 3 + 1] = g;
            o[pixelOffset + i * 3 + 2] = b;
        }
        return o;
    }
}
