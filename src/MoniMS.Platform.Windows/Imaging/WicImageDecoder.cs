using System.Runtime.InteropServices;
using MoniMS.Core.Desktop;

namespace MoniMS.Platform.Windows.Imaging;

/// <summary>
/// SkiaSharp가 못 읽는 형식(TIFF 등)을 Windows Imaging Component(WIC)로 읽는다.
/// 첫 프레임을 미리 곱한 BGRA로 바꾸고, 최대 변 maxSide 이하로 줄이고, EXIF 회전을 반영한다.
/// 어떤 오류든 null (예외를 던지지 않는다).
/// </summary>
public sealed partial class WicImageDecoder : IFallbackImageDecoder
{
    private static readonly Guid Pbgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc910"); // GUID_WICPixelFormat32bppPBGRA

    public DecodedPixels? Decode(byte[] data, int maxSide)
    {
        if (data.Length == 0 || maxSide <= 0)
            return null;
        // 만든 COM 객체는 끝나면 모두 놓는다
        var created = new List<object>();
        T Track<T>(T com) where T : class
        {
            created.Add(com);
            return com;
        }
        // WIC 스트림은 버퍼를 복사하지 않으므로 디코딩이 끝날 때까지 고정해 둔다
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var factory = Track((IWICImagingFactory)new WICImagingFactoryClass());
            var stream = Track(factory.CreateStream());
            stream.InitializeFromMemory(pin.AddrOfPinnedObject(), (uint)data.Length);
            var decoder = Track(factory.CreateDecoderFromStream(stream, IntPtr.Zero, WicDecodeOptions.CacheOnDemand));
            var frame = Track(decoder.GetFrame(0));
            var orientation = ReadOrientation(frame, created);

            // 미리 곱한 BGRA로 바꾼 뒤 줄이고 돌린다 (줄이기는 형식에 따라 안 되는 경우가 있어서 먼저 바꾼다)
            var converter = Track(factory.CreateFormatConverter());
            var format = Pbgra32;
            converter.Initialize(frame, ref format, WicDitherType.None, IntPtr.Zero, 0, WicPaletteType.Custom);
            IWICBitmapSource source = converter;

            source.GetSize(out var width, out var height);
            if (width == 0 || height == 0)
                return null;
            var longest = Math.Max(width, height);
            if (longest > maxSide)
            {
                var scale = (double)maxSide / longest;
                var scaler = Track(factory.CreateBitmapScaler());
                scaler.Initialize(source, (uint)Math.Max(1, Math.Round(width * scale)), (uint)Math.Max(1, Math.Round(height * scale)),
                    WicInterpolationMode.Fant);
                source = scaler;
            }

            foreach (var transform in Transforms(orientation))
            {
                var rotator = Track(factory.CreateBitmapFlipRotator());
                rotator.Initialize(source, transform);
                source = rotator;
            }

            source.GetSize(out width, out height);
            var stride = checked((int)width * 4);
            var pixels = new byte[checked(stride * (int)height)];
            var target = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                source.CopyPixels(IntPtr.Zero, (uint)stride, (uint)pixels.Length, target.AddrOfPinnedObject());
            }
            finally
            {
                target.Free();
            }
            return new DecodedPixels((int)width, (int)height, pixels);
        }
        catch (Exception)
        {
            return null; // 지원하지 않는 형식, 깨진 파일, 메모리 부족 등
        }
        finally
        {
            for (var i = created.Count - 1; i >= 0; i--)
                Marshal.ReleaseComObject(created[i]);
            pin.Free();
        }
    }

    /// <summary>
    /// EXIF 회전값(1~8)을 WIC 변환 순서로. 회전과 뒤집기를 함께 쓰는 5, 7은 뒤집은 뒤 돌리도록 둘로 나눈다
    /// (WIC 한 번에 두 옵션을 주면 적용 순서가 문서에 없다).
    /// </summary>
    internal static WicTransform[] Transforms(int orientation) => orientation switch
    {
        2 => [WicTransform.FlipHorizontal],
        3 => [WicTransform.Rotate180],
        4 => [WicTransform.FlipVertical],
        5 => [WicTransform.FlipHorizontal, WicTransform.Rotate270],
        6 => [WicTransform.Rotate90],
        7 => [WicTransform.FlipHorizontal, WicTransform.Rotate90],
        8 => [WicTransform.Rotate270],
        _ => [],
    };

    /// <summary>System.Photo.Orientation (1~8). 없거나 읽을 수 없으면 1.</summary>
    private static int ReadOrientation(IWICBitmapFrameDecode frame, List<object> created)
    {
        var value = default(PropVariant);
        try
        {
            var reader = frame.GetMetadataQueryReader();
            created.Add(reader);
            reader.GetMetadataByName("System.Photo.Orientation", ref value);
            return value.Type == VarTypeUi2 && (ushort)value.Data1 is >= 1 and <= 8 and var o ? o : 1;
        }
        catch (Exception)
        {
            return 1; // 메타데이터가 없는 파일
        }
        finally
        {
            _ = PropVariantClear(ref value);
        }
    }

    private const ushort VarTypeUi2 = 18; // VT_UI2

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant value);
}

// ---------------- WIC COM 정의 (Windows SDK wincodec.h) ----------------
// 메서드 순서가 vtable 순서라 바꾸면 안 됨. 쓰지 않는 메서드도 자리를 채우려고 선언해 둔다.
// HRESULT가 실패면 COMException이 난다 (Decode가 모두 잡는다).

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort Type;
    public ushort Reserved1;
    public ushort Reserved2;
    public ushort Reserved3;
    public IntPtr Data1;
    public IntPtr Data2;
}

internal enum WicDecodeOptions
{
    CacheOnDemand = 0,
}

internal enum WicDitherType
{
    None = 0,
}

internal enum WicPaletteType
{
    Custom = 0,
}

internal enum WicInterpolationMode
{
    Fant = 3,
}

internal enum WicTransform
{
    Rotate90 = 1,      // 시계 방향
    Rotate180 = 2,
    Rotate270 = 3,
    FlipHorizontal = 8,
    FlipVertical = 16,
}

[ComImport]
[Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")]
internal class WICImagingFactoryClass
{
}

[ComImport]
[Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICImagingFactory
{
    void CreateDecoderFromFilename();

    IWICBitmapDecoder CreateDecoderFromStream(IWICStream stream, IntPtr vendor, WicDecodeOptions options);

    void CreateDecoderFromFileHandle();

    void CreateComponentInfo();

    void CreateDecoder();

    void CreateEncoder();

    void CreatePalette();

    IWICFormatConverter CreateFormatConverter();

    IWICBitmapScaler CreateBitmapScaler();

    void CreateBitmapClipper();

    IWICBitmapFlipRotator CreateBitmapFlipRotator();

    IWICStream CreateStream();
}

[ComImport]
[Guid("135ff860-22b7-4ddf-b0f6-218f4f299a43")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICStream
{
    // ISequentialStream
    void Read();

    void Write();

    // IStream
    void Seek();

    void SetSize();

    void CopyTo();

    void Commit();

    void Revert();

    void LockRegion();

    void UnlockRegion();

    void Stat();

    void Clone();

    // IWICStream
    void InitializeFromIStream();

    void InitializeFromFilename();

    void InitializeFromMemory(IntPtr buffer, uint size);
}

[ComImport]
[Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapDecoder
{
    void QueryCapability();

    void Initialize();

    void GetContainerFormat();

    void GetDecoderInfo();

    void CopyPalette();

    void GetMetadataQueryReader();

    void GetPreview();

    void GetColorContexts();

    void GetThumbnail();

    uint GetFrameCount();

    IWICBitmapFrameDecode GetFrame(uint index);
}

[ComImport]
[Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapSource
{
    void GetSize(out uint width, out uint height);

    void GetPixelFormat(out Guid format);

    void GetResolution(out double dpiX, out double dpiY);

    void CopyPalette(IntPtr palette);

    void CopyPixels(IntPtr rect, uint stride, uint bufferSize, IntPtr buffer);
}

[ComImport]
[Guid("3b16811b-6a43-4ec9-a813-3d930c13b940")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapFrameDecode : IWICBitmapSource
{
    // IWICBitmapSource (상속한 메서드도 vtable 자리 때문에 다시 적는다)
    new void GetSize(out uint width, out uint height);

    new void GetPixelFormat(out Guid format);

    new void GetResolution(out double dpiX, out double dpiY);

    new void CopyPalette(IntPtr palette);

    new void CopyPixels(IntPtr rect, uint stride, uint bufferSize, IntPtr buffer);

    // IWICBitmapFrameDecode
    IWICMetadataQueryReader GetMetadataQueryReader();

    void GetColorContexts();

    void GetThumbnail();
}

[ComImport]
[Guid("30989668-e1c9-4597-b395-458eedb808df")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICMetadataQueryReader
{
    void GetContainerFormat();

    void GetLocation();

    void GetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, ref PropVariant value);
}

[ComImport]
[Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICFormatConverter : IWICBitmapSource
{
    new void GetSize(out uint width, out uint height);

    new void GetPixelFormat(out Guid format);

    new void GetResolution(out double dpiX, out double dpiY);

    new void CopyPalette(IntPtr palette);

    new void CopyPixels(IntPtr rect, uint stride, uint bufferSize, IntPtr buffer);

    void Initialize(IWICBitmapSource source, ref Guid format, WicDitherType dither, IntPtr palette, double alphaThreshold,
        WicPaletteType paletteType);
}

[ComImport]
[Guid("00000302-a8f2-4877-ba0a-fd2b6645fb94")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapScaler : IWICBitmapSource
{
    new void GetSize(out uint width, out uint height);

    new void GetPixelFormat(out Guid format);

    new void GetResolution(out double dpiX, out double dpiY);

    new void CopyPalette(IntPtr palette);

    new void CopyPixels(IntPtr rect, uint stride, uint bufferSize, IntPtr buffer);

    void Initialize(IWICBitmapSource source, uint width, uint height, WicInterpolationMode mode);
}

[ComImport]
[Guid("5009834f-2d6a-41ce-9e1b-17c5aff7a782")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IWICBitmapFlipRotator : IWICBitmapSource
{
    new void GetSize(out uint width, out uint height);

    new void GetPixelFormat(out Guid format);

    new void GetResolution(out double dpiX, out double dpiY);

    new void CopyPalette(IntPtr palette);

    new void CopyPixels(IntPtr rect, uint stride, uint bufferSize, IntPtr buffer);

    void Initialize(IWICBitmapSource source, WicTransform options);
}
