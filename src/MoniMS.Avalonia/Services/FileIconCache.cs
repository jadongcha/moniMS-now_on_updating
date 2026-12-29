using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 파일·폴더 아이콘 캐시. 아이콘 읽기는 <see cref="IFileIconSource"/>가 전용 스레드에서 하고, 여기서는 결과를 Avalonia 비트맵으로 바꿔 모아 둔다.
/// 실행 파일·바로 가기처럼 파일마다 다른 것만 파일별로, 나머지는 확장자별로 한 번만 읽는다.
/// </summary>
public sealed class FileIconCache(IFileIconSource source)
{
    /// <summary>파일별 아이콘은 폴더를 돌아다닐수록 쌓이므로 이만큼 넘으면 비운다.</summary>
    internal const int MaxPerFileIcons = 2000;

    private static readonly Vector Dpi = new(96, 96);

    private readonly Dictionary<string, Bitmap?> _typeIcons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap?> _fileIcons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Action<Bitmap?>>> _waiting = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 이미 읽은 아이콘이면 바로 돌려준다. 아니면 null을 돌려주고, 읽은 뒤 UI 스레드에서 <paramref name="loaded"/>를 부른다.
    /// 읽지 못한 아이콘(null)도 기억한다. UI 스레드에서만 호출.
    /// </summary>
    public Bitmap? Get(string path, bool isFolder, FileAttributes attributes, Action<Bitmap?> loaded)
    {
        var request = source.CreateRequest(path, isFolder, attributes);
        var cache = request.PerFile ? _fileIcons : _typeIcons;
        if (cache.TryGetValue(request.Key, out var icon))
            return icon;
        if (_waiting.TryGetValue(request.Key, out var list))
        {
            list.Add(loaded);
            return null;
        }
        _waiting[request.Key] = [loaded];
        _ = LoadAsync(request);
        return null;
    }

    /// <summary>
    /// 표시 이름 (예: Documents → "문서"). 바탕 화면·문서처럼 이름이 바뀌어 보이는 폴더는 desktop.ini를 열기 때문에
    /// 네트워크 폴더면 UI 스레드에서 읽을 때 멈출 수 있어 전용 스레드에서 읽는다.
    /// </summary>
    public Task<string> GetDisplayNameAsync(string path) => source.GetDisplayNameAsync(path);

    private async Task LoadAsync(FileIconRequest request)
    {
        Bitmap? bitmap = null;
        try
        {
            bitmap = ToBitmap(await source.LoadAsync(request).ConfigureAwait(false));
        }
        catch (Exception)
        {
            // 고장 난 셸 확장 등: 아이콘 없이 보여 준다
        }
        // 동기로 끝나는 읽기여도 Get 안에서 콜백이 불리지 않도록 항상 UI 스레드 큐를 거친다
        Dispatcher.UIThread.Post(() => Complete(request, bitmap), DispatcherPriority.Background);
    }

    private void Complete(FileIconRequest request, Bitmap? icon)
    {
        if (request.PerFile)
        {
            // 비트맵은 아직 줄에서 쓰는 중일 수 있어서 비울 때 Dispose하지 않는다 (가비지 수집이 거둔다)
            if (_fileIcons.Count >= MaxPerFileIcons)
                _fileIcons.Clear();
            _fileIcons[request.Key] = icon;
        }
        else
        {
            _typeIcons[request.Key] = icon;
        }
        if (_waiting.Remove(request.Key, out var list))
        {
            foreach (var callback in list)
            {
                try
                {
                    callback(icon);
                }
                catch (Exception)
                {
                    // 한 줄의 콜백이 실패해도 나머지 줄은 알린다
                }
            }
        }
    }

    /// <summary>Bgra8888, 미리 곱한 알파로 복사한다. 크기와 픽셀 수가 맞지 않으면 null.</summary>
    private static Bitmap? ToBitmap(DecodedPixels? pixels)
    {
        if (pixels is not { Width: > 0, Height: > 0 } || pixels.Bgra.LongLength < (long)pixels.Width * pixels.Height * 4)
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
}
