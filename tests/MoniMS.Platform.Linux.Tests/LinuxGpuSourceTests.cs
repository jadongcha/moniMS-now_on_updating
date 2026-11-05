using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class LinuxGpuSourceTests
{
    private static readonly GpuUsage None = new(null, null, false);

    private static FakeRoot AddAmd(FakeRoot root, string card, string? busy, string? vramUsed = null, bool sleeping = false)
    {
        root.Write($"sys/class/drm/{card}/device/vendor", "0x1002\n");
        if (busy is not null)
            root.Write($"sys/class/drm/{card}/device/gpu_busy_percent", busy + "\n");
        if (vramUsed is not null)
            root.Write($"sys/class/drm/{card}/device/mem_info_vram_used", vramUsed + "\n");
        if (sleeping)
            root.Write($"sys/class/drm/{card}/device/power/runtime_status", "suspended\n");
        return root;
    }

    private static FakeRoot AddNvidia(FakeRoot root, string card, bool sleeping = false, bool runtimePm = false)
    {
        root.Write($"sys/class/drm/{card}/device/vendor", "0x10de\n");
        root.Write($"sys/class/drm/{card}/device/power/runtime_status", sleeping ? "suspended\n" : "active\n");
        root.Write($"sys/class/drm/{card}/device/power/control", runtimePm ? "auto\n" : "on\n");
        return root;
    }

    private static GpuUsage Read(FakeRoot root, FakeNvml? nvml = null)
    {
        var source = new LinuxGpuSource(root.Root, new NvmlGpuReader(root.Root, nvml ?? new FakeNvml()));
        source.Initialize();
        return source.Read();
    }

    [Fact]
    public void No_gpu_is_unavailable()
    {
        using var root = new FakeRoot();

        Assert.Equal(None, Read(root));
    }

    [Fact]
    public void Intel_gpu_is_unavailable()
    {
        using var root = new FakeRoot().Write("sys/class/drm/card0/device/vendor", "0x8086\n");

        Assert.Equal(None, Read(root));
    }

    [Fact]
    public void Amd_usage_and_vram_come_from_sysfs()
    {
        using var root = AddAmd(new FakeRoot(), "card0", "37", "1073741824");

        Assert.Equal(new GpuUsage(37, 1073741824, false), Read(root));
    }

    [Fact]
    public void Amd_card_that_refuses_the_read_is_unavailable()
    {
        using var root = AddAmd(new FakeRoot(), "card0", busy: null);

        Assert.Equal(None, Read(root));
    }

    [Fact]
    public void Nvidia_values_come_from_nvml()
    {
        using var root = AddNvidia(new FakeRoot(), "card0");
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA GeForce RTX 4090", 60, 2048, 4096, 55));

        Assert.Equal(new GpuUsage(60, 2048, false), Read(root, nvml));
    }

    [Fact]
    public void Nvml_is_tried_without_a_drm_card()
    {
        using var root = new FakeRoot(); // WSL2의 NVIDIA GPU는 DRM 폴더가 없다
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA GeForce RTX 4090", 60, 2048, 4096, 55));

        Assert.Equal(new GpuUsage(60, 2048, false), Read(root, nvml));
    }

    [Fact]
    public void Busiest_gpu_is_shown()
    {
        using var root = AddAmd(new FakeRoot(), "card0", "10", "100");
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA", 60, 2048, 4096, 55));

        Assert.Equal(new GpuUsage(60, 2048, false), Read(root, nvml));
    }

    [Fact]
    public void Tie_prefers_the_gpu_with_known_memory()
    {
        using var root = AddAmd(new FakeRoot(), "card0", "0", sleeping: true);
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA", 0, 2048, 4096, 55));

        Assert.Equal(new GpuUsage(0, 2048, false), Read(root, nvml));
    }

    [Fact]
    public void Sleeping_amd_gpu_reads_as_idle_without_touching_its_files()
    {
        using var root = AddAmd(new FakeRoot(), "card0", "99", "100", sleeping: true);

        Assert.Equal(new GpuUsage(0, null, false), Read(root));
    }

    [Fact]
    public void Sleeping_nvidia_gpu_reads_as_idle_without_calling_nvml()
    {
        using var root = AddNvidia(new FakeRoot(), "card0", sleeping: true);
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA", 60, 2048, 4096, 55));

        Assert.Equal(new GpuUsage(0, null, false), Read(root, nvml));
        Assert.Equal(0, nvml.Reads);
    }

    [Fact]
    public void Nvidia_card_without_nvml_is_unavailable()
    {
        using var root = AddNvidia(new FakeRoot(), "card0");

        Assert.Equal(None, Read(root));
    }

    [Fact]
    public void Usage_is_clamped_to_100_percent()
    {
        using var root = AddAmd(new FakeRoot(), "card0", "150");

        Assert.Equal(100, Read(root).Percent);
    }
}

public class NvmlGpuReaderTests
{
    private static FakeRoot AddNvidia(string runtimeStatus, string control) => new FakeRoot()
        .Write("sys/class/drm/card0/device/vendor", "0x10de\n")
        .Write("sys/class/drm/card0/device/power/runtime_status", runtimeStatus + "\n")
        .Write("sys/class/drm/card0/device/power/control", control + "\n");

    [Fact]
    public void Connection_stays_open_when_the_gpu_cannot_sleep()
    {
        using var root = AddNvidia("active", "on");
        var nvml = new FakeNvml();

        new NvmlGpuReader(root.Root, nvml).Read();

        Assert.Equal(1, nvml.Reads);
        Assert.Equal(0, nvml.Closes);
    }

    [Fact]
    public void Connection_closes_after_each_read_when_the_gpu_can_sleep()
    {
        using var root = AddNvidia("active", "auto"); // 연결을 열어 두면 GPU가 잠들지 못할 수 있다
        var nvml = new FakeNvml();
        var reader = new NvmlGpuReader(root.Root, nvml);

        reader.Read();
        reader.Read();

        Assert.Equal(2, nvml.Reads);
        Assert.Equal(2, nvml.Closes);
    }

    [Fact]
    public void All_gpus_sleeping_skips_nvml()
    {
        using var root = AddNvidia("suspended", "auto");
        var nvml = new FakeNvml();
        var reader = new NvmlGpuReader(root.Root, nvml);

        Assert.Empty(reader.Read());
        Assert.True(reader.AllCardsSleeping);
        Assert.Equal(0, nvml.Reads);
    }

    [Fact]
    public void Waking_gpu_is_noticed_on_the_next_read()
    {
        using var root = AddNvidia("suspended", "auto");
        var nvml = new FakeNvml();
        var reader = new NvmlGpuReader(root.Root, nvml);
        reader.Read();

        root.Write("sys/class/drm/card0/device/power/runtime_status", "active\n");
        reader.Read();

        Assert.Equal(1, nvml.Reads);
    }
}

public class NvmlLibraryTests
{
    [Fact]
    public void Missing_library_gives_no_gpus_instead_of_failing()
    {
        if (OperatingSystem.IsLinux())
            return; // 리눅스에는 진짜 라이브러리가 있을 수 있다

        var nvml = new NvmlLibrary();

        Assert.Empty(nvml.Read());
        Assert.Empty(nvml.Read()); // 지원 안 됨을 기억해 두고 다시 시도하지 않아도 같다
        nvml.Close();
    }
}
