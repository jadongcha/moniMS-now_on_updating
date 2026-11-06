using Avalonia.Media.Imaging;

namespace MoniMS.Avalonia.Imaging;

/// <summary>
/// 불러온 이미지. GIF 애니메이션이면 Frames/Delays에 완성된(합성된) 프레임이 들어 있다.
/// 프레임 비트맵은 이 객체가 가지므로 다 쓰면 Dispose한다.
/// </summary>
public sealed record LoadedImage(IReadOnlyList<Bitmap> Frames, IReadOnlyList<TimeSpan> Delays) : IDisposable
{
    public Bitmap First => Frames[0];

    public bool IsAnimated => Frames.Count > 1;

    /// <summary>가로 / 세로 (화면에 보이는 방향 기준). 높이가 0이면 1.</summary>
    public double AspectRatio => First.PixelSize.Height == 0 ? 1 : (double)First.PixelSize.Width / First.PixelSize.Height;

    /// <summary>프레임 비트맵을 해제한다.</summary>
    public void Dispose()
    {
        foreach (var frame in Frames)
            frame.Dispose();
    }
}
