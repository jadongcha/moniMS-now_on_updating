using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class LinuxStaticInfoSourceTests
{
    private sealed class FakeMemory : IMemoryInfoSource
    {
        public MemoryInfo Read() => new(8192, 1024);
    }

    private static StaticSystemInfo Read(FakeRoot root, FakeNvml? nvml = null) =>
        new LinuxStaticInfoSource(root.Root, new FakeMemory(), new NvmlGpuReader(root.Root, nvml ?? new FakeNvml())).Read();

    [Theory]
    [InlineData("PRETTY_NAME=\"Ubuntu 24.04.4 LTS\"\nNAME=\"Ubuntu\"\n", "Ubuntu 24.04.4 LTS")]
    [InlineData("NAME=Arch\nPRETTY_NAME='Arch Linux'\n", "Arch Linux")]
    [InlineData("PRETTY_NAME=Fedora\n", "Fedora")]
    [InlineData("NAME=\"Ubuntu\"\n", "Linux")]
    public void Os_name_comes_from_os_release(string content, string expected)
    {
        using var root = new FakeRoot().Write("etc/os-release", content);

        var info = Read(root);

        Assert.Equal(expected, info.OsName);
        Assert.Equal("", info.OsDisplayVersion);
    }

    [Fact]
    public void Os_release_is_also_found_in_usr_lib()
    {
        using var root = new FakeRoot().Write("usr/lib/os-release", "PRETTY_NAME=\"Debian 13\"\n");

        Assert.Equal("Debian 13", Read(root).OsName);
    }

    [Fact]
    public void Build_is_the_kernel_version()
    {
        using var root = new FakeRoot().Write("proc/sys/kernel/osrelease", "6.6.87.2-microsoft-standard-WSL2\n");

        Assert.Equal("6.6.87.2-microsoft-standard-WSL2", Read(root).OsBuild);
    }

    [Fact]
    public void Cpu_name_comes_from_the_first_model_name()
    {
        using var root = new FakeRoot().Write("proc/cpuinfo",
            "processor\t: 0\nmodel name\t: Intel(R) Core(TM) Ultra 7 258V\n\nprocessor\t: 1\nmodel name\t: other\n");

        Assert.Equal("Intel(R) Core(TM) Ultra 7 258V", Read(root).CpuName);
    }

    [Fact]
    public void Motherboard_joins_vendor_and_name()
    {
        using var root = new FakeRoot()
            .Write("sys/class/dmi/id/board_vendor", "ASUSTeK COMPUTER INC.\n")
            .Write("sys/class/dmi/id/board_name", "ROG STRIX B650E-F\n");

        Assert.Equal("ASUSTeK COMPUTER INC. ROG STRIX B650E-F", Read(root).Motherboard);
    }

    [Fact]
    public void Missing_files_give_placeholders_instead_of_failing()
    {
        using var root = new FakeRoot();

        var info = Read(root);

        Assert.Equal("Linux", info.OsName);
        Assert.Equal("", info.OsBuild);
        Assert.Equal("Unknown CPU", info.CpuName);
        Assert.Equal("Unknown", info.Motherboard);
        Assert.Empty(info.Gpus);
        Assert.Equal(8192UL, info.TotalMemoryBytes);
        Assert.True(info.LogicalProcessors > 0);
    }

    [Fact]
    public void Gpus_list_names_and_vram_from_drm_cards()
    {
        using var root = new FakeRoot()
            .Write("sys/class/drm/card0/device/vendor", "0x1002\n")
            .Write("sys/class/drm/card0/device/device", "0x73bf\n")
            .Write("sys/class/drm/card0/device/mem_info_vram_total", "17163091968\n")
            .Write("sys/class/drm/card1/device/vendor", "0x8086\n")
            .Write("sys/class/drm/card1/device/device", "0x64a0\n");

        Assert.Equal([new GpuAdapterInfo("AMD GPU", 17163091968), new GpuAdapterInfo("Intel GPU", 0)], Read(root).Gpus);
    }

    [Fact]
    public void Sleeping_gpu_is_listed_without_touching_its_vram_file()
    {
        using var root = new FakeRoot()
            .Write("sys/class/drm/card0/device/vendor", "0x1002\n")
            .Write("sys/class/drm/card0/device/mem_info_vram_total", "17163091968\n")
            .Write("sys/class/drm/card0/device/power/runtime_status", "suspended\n");

        Assert.Equal([new GpuAdapterInfo("AMD GPU", 0)], Read(root).Gpus);
    }

    [Fact]
    public void Nvml_names_and_vram_replace_nvidia_drm_cards()
    {
        using var root = new FakeRoot()
            .Write("sys/class/drm/card0/device/vendor", "0x1002\n")
            .Write("sys/class/drm/card1/device/vendor", "0x10de\n");
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA GeForce RTX 4090", 0, 0, 24000, null));

        Assert.Equal([new GpuAdapterInfo("AMD GPU", 0), new GpuAdapterInfo("NVIDIA GeForce RTX 4090", 24000)], Read(root, nvml).Gpus);
    }

    [Fact]
    public void Sleeping_nvidia_gpu_keeps_its_drm_name()
    {
        using var root = new FakeRoot()
            .Write("sys/class/drm/card0/device/vendor", "0x10de\n")
            .Write("sys/class/drm/card0/device/power/runtime_status", "suspended\n");
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA GeForce RTX 4090", 0, 0, 24000, null));

        Assert.Equal([new GpuAdapterInfo("NVIDIA GPU", 0)], Read(root, nvml).Gpus);
    }

    [Fact]
    public void Identical_gpu_names_are_listed_once()
    {
        using var root = new FakeRoot()
            .Write("sys/class/drm/card0/device/vendor", "0x10de\n")
            .Write("sys/class/drm/card1/device/vendor", "0x10de\n");

        Assert.Single(Read(root).Gpus);
    }
}
