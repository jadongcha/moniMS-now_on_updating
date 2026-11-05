using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class ProcMemorySourceTests
{
    private const string MemInfoPath = "proc/meminfo";

    [Fact]
    public void Reads_total_and_available_in_bytes()
    {
        using var root = new FakeRoot().Write(MemInfoPath,
            "MemTotal:       16122076 kB\nMemFree:        15349992 kB\nMemAvailable:   15565684 kB\nBuffers: 1 kB\n");

        Assert.Equal(new MemoryInfo(16122076UL * 1024, 15565684UL * 1024), new ProcMemorySource(root.Root).Read());
    }

    [Fact]
    public void Falls_back_to_free_memory_without_MemAvailable()
    {
        using var root = new FakeRoot().Write(MemInfoPath, "MemTotal: 2000 kB\nMemFree: 500 kB\n");

        Assert.Equal(new MemoryInfo(2000UL * 1024, 500UL * 1024), new ProcMemorySource(root.Root).Read());
    }

    [Fact]
    public void Missing_file_reads_as_zero()
    {
        using var root = new FakeRoot();

        Assert.Equal(default, new ProcMemorySource(root.Root).Read());
    }
}
