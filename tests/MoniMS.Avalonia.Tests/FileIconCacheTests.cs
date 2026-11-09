using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Files;

namespace MoniMS.Avalonia.Tests;

public sealed class FileIconCacheTests
{
    /// <summary>조건이 될 때까지 UI 스레드 큐를 돌리며 기다린다 (최대 5초).</summary>
    internal static async Task Until(Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>모든 파일이 자기만의 아이콘을 갖는 원본 (파일별 캐시 시험용).</summary>
    private sealed class PerFileIcons : IFileIconSource
    {
        public int Loads { get; private set; }

        public FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes) => new(path, path, true, 0);

        public Task<DecodedPixels?> LoadAsync(FileIconRequest request)
        {
            Loads++;
            return Task.FromResult<DecodedPixels?>(new DecodedPixels(1, 1, [1, 2, 3, 255]));
        }

        public Task<string> GetDisplayNameAsync(string path) => Task.FromResult(path);

        public void Dispose()
        {
        }
    }

    [AvaloniaFact]
    public async Task Same_extension_loads_one_icon()
    {
        var source = new FakeFileIcons();
        var cache = new FileIconCache(source);
        Bitmap? first = null, second = null;

        Assert.Null(cache.Get("a.txt", false, FileAttributes.Normal, b => first = b));
        Assert.Null(cache.Get("b.txt", false, FileAttributes.Normal, b => second = b));
        await Until(() => first is not null && second is not null);

        Assert.Equal(1, source.Loads);
        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Same(first, cache.Get("c.txt", false, FileAttributes.Normal, _ => { }));
    }

    [AvaloniaFact]
    public async Task Null_icons_are_remembered()
    {
        var source = new FakeFileIcons { Available = false };
        var cache = new FileIconCache(source);
        var calls = 0;

        Assert.Null(cache.Get("a.txt", false, FileAttributes.Normal, _ => calls++));
        await Until(() => calls > 0);
        var again = false;
        Assert.Null(cache.Get("b.txt", false, FileAttributes.Normal, _ => again = true));
        await Task.Delay(30);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, calls);
        Assert.False(again); // 이미 알고 있는 null은 다시 읽지 않는다
        Assert.Equal(1, source.Loads);
    }

    [AvaloniaFact]
    public async Task Per_file_cache_is_emptied_past_its_limit_without_disposing()
    {
        var source = new PerFileIcons();
        var cache = new FileIconCache(source);
        Bitmap? first = null;
        cache.Get("f0", false, FileAttributes.Normal, b => first = b);
        await Until(() => first is not null);

        var done = 0;
        for (var i = 1; i <= FileIconCache.MaxPerFileIcons; i++)
            cache.Get("f" + i, false, FileAttributes.Normal, _ => done++);
        await Until(() => done == FileIconCache.MaxPerFileIcons);

        Assert.Equal(FileIconCache.MaxPerFileIcons, done);
        Assert.NotNull(first);
        Assert.Equal(1, first.PixelSize.Width); // 비웠어도 이전 비트맵은 여전히 쓸 수 있다
        var loads = source.Loads;
        Assert.Null(cache.Get("f0", false, FileAttributes.Normal, _ => { })); // 비워져서 다시 읽는다
        await Until(() => source.Loads > loads);
        Assert.Equal(loads + 1, source.Loads);
    }
}
