using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Windows.SystemInfo;

namespace MoniMS.Platform.Windows.Tests;

public class WindowsSystemInfoTests
{
    [Theory]
    [InlineData(22631, "Professional", "Windows 11 Pro")]
    [InlineData(26100, "Core", "Windows 11 Home")]
    [InlineData(19045, "Professional", "Windows 10 Pro")]
    [InlineData(22000, "", "Windows 11")]
    public void OsName_uses_build_number_not_product_name(int build, string edition, string expected) =>
        Assert.Equal(expected, StaticInfoReader.BuildOsName(build, edition));

    [Fact]
    public void GpuEngineKey_groups_processes_on_same_engine()
    {
        var a = GpuUsageProvider.EngineKey("pid_1200_luid_0x00000000_0x0000D1B6_phys_0_eng_0_engtype_3D");
        var b = GpuUsageProvider.EngineKey("pid_8812_luid_0x00000000_0x0000D1B6_phys_0_eng_0_engtype_3D");
        var c = GpuUsageProvider.EngineKey("pid_8812_luid_0x00000000_0x0000D1B6_phys_0_eng_3_engtype_VideoDecode");
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Theory]
    [InlineData(2_000_000_000UL, 300_000_000UL, 2_000_000_000UL, false)] // 외장 GPU: 전용 메모리(VRAM)
    [InlineData(0UL, 1_200_000_000UL, 1_200_000_000UL, true)] // 내장 GPU: 전용 사용량이 늘 0 → 공유 메모리
    [InlineData(0UL, 0UL, 0UL, false)]
    public void Gpu_memory_falls_back_to_shared_memory_on_integrated_gpus(ulong dedicated, ulong shared, ulong used, bool isShared) =>
        Assert.Equal((used, isShared), GpuUsageProvider.ChooseMemory(dedicated, shared));

    [Fact]
    public void Gpu_memory_is_unknown_without_counters() => Assert.Null(GpuUsageProvider.ChooseMemory(null, null));

    /// <summary>생성자가 하던 준비를 Initialize로 옮겼으므로, 그 전에 읽어도 터지지 않아야 한다.</summary>
    [Fact]
    public void Providers_read_safely_before_initialize()
    {
        using var cpu = new CpuUsageProvider();
        Assert.Equal(0, cpu.Read());
        Assert.Equal(new GpuUsage(null, null, false), new GpuUsageProvider().Read());
    }

    [Fact]
    public void Memory_source_reports_the_physical_memory()
    {
        var memory = new WindowsMemoryInfoSource().Read();
        Assert.True(memory.TotalBytes > 0);
        Assert.InRange(memory.AvailableBytes, 0UL, memory.TotalBytes);
    }
}
