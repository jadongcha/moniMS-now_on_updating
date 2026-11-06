namespace MoniMS.Core.Desktop;

/// <summary>미리 곱한 알파의 BGRA (stride = Width*4). 회전(EXIF) 반영, 최대 변 maxSide 이하로 줄인 것.</summary>
public sealed record DecodedPixels(int Width, int Height, byte[] Bgra);

/// <summary>
/// SkiaSharp가 못 읽는 형식(Windows의 TIFF 등)을 OS 기능으로 읽는다. 못 읽으면 null, 예외를 던지지 않는다.
/// </summary>
public interface IFallbackImageDecoder
{
    DecodedPixels? Decode(byte[] data, int maxSide);
}
