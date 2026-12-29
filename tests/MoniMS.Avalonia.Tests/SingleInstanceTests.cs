using MoniMS.Avalonia.Services;

namespace MoniMS.Avalonia.Tests;

// 리눅스용 잠금 파일만 시험한다. Windows용(이름 있는 뮤텍스)은 실제 MoniMS와 같은 이름을 쓰므로
// 테스트에서 잡으면 설치된 MoniMS를 끈다.
public sealed class SingleInstanceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MoniMS.SingleInstanceTests." + Guid.NewGuid().ToString("N"));

    private string LockPath => Path.Combine(_dir, "moniMS.lock");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Lock_file_allows_only_one_instance()
    {
        using var first = new LockFileInstance(LockPath);
        using var second = new LockFileInstance(LockPath);

        Assert.True(first.TryAcquire());
        Assert.False(second.TryAcquire());
    }

    [Fact]
    public void Lock_file_can_be_taken_again_after_dispose()
    {
        var first = new LockFileInstance(LockPath);
        Assert.True(first.TryAcquire());
        first.Dispose();

        using var second = new LockFileInstance(LockPath);
        Assert.True(second.TryAcquire());
    }

    [Fact]
    public void Lock_file_survives_a_stale_file_from_a_crash()
    {
        // 강제 종료된 앱이 잠금 파일만 남기고 간 경우: 파일은 있지만 아무도 잠그고 있지 않다
        Directory.CreateDirectory(_dir);
        File.WriteAllText(LockPath, "12345");

        using var instance = new LockFileInstance(LockPath);
        Assert.True(instance.TryAcquire());
    }

    // 예전 빌드 넘겨받기는 앱 실행 파일(MoniMS.exe)만 끈다. 테스트·도구 실행 파일은 이름이 MoniMS로 시작해도 건드리지 않는다.
    [Theory]
    [InlineData("MoniMS", true)]
    [InlineData("moniMS", true)]
    [InlineData("MONIMS", true)]
    [InlineData("MoniMS.Avalonia", false)]
    [InlineData("MoniMS.App.Tests", false)]
    [InlineData("MoniMS.Diagnose", false)]
    [InlineData("MoniMSx", false)]
    [InlineData("", false)]
    public void Only_the_exact_app_name_counts_as_an_older_build(string name, bool expected) =>
        Assert.Equal(expected, SingleInstance.IsMoniMSProcess(name));
}
