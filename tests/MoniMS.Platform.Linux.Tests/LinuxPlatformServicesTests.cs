using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.Desktop;
using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.Desktop;

namespace MoniMS.Platform.Linux.Tests;

public class LinuxPlatformServicesTests
{
    /// <summary>등록이 빠지면 실행할 때에야 터지므로 여기서 미리 잡는다.</summary>
    [Theory]
    [InlineData(typeof(ICpuUsageSource))]
    [InlineData(typeof(IGpuUsageSource))]
    [InlineData(typeof(IMemoryInfoSource))]
    [InlineData(typeof(IStaticInfoSource))]
    [InlineData(typeof(IDiskSource))]
    [InlineData(typeof(ISensorSource))]
    public void Every_system_info_source_is_registered(Type service)
    {
        using var root = new FakeRoot();
        using var provider = new ServiceCollection().AddLinuxPlatform(root.Root).BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService(service));
    }

    [Fact]
    public void Widget_windows_use_the_x11_platform()
    {
        using var root = new FakeRoot();
        using var provider = new ServiceCollection().AddLinuxPlatform(root.Root).BuildServiceProvider();

        Assert.IsType<X11WidgetWindowPlatform>(provider.GetRequiredService<IWidgetWindowPlatform>());
    }

    [Fact]
    public async Task System_monitor_reads_a_whole_fake_system()
    {
        using var root = new FakeRoot()
            .Write("proc/stat", "cpu  100 0 0 900 0 0 0 0 0 0\n")
            .Write("proc/meminfo", "MemTotal: 2048 kB\nMemAvailable: 1024 kB\n")
            .Write("etc/os-release", "PRETTY_NAME=\"Fake Linux\"\n")
            .Write("sys/class/hwmon/hwmon0/name", "coretemp\n")
            .Write("sys/class/hwmon/hwmon0/temp1_label", "Package id 0\n")
            .Write("sys/class/hwmon/hwmon0/temp1_input", "58000\n");
        using var provider = new ServiceCollection()
            .AddLinuxPlatform(root.Root)
            .AddSingleton<SystemMonitor>()
            .BuildServiceProvider();
        var monitor = provider.GetRequiredService<SystemMonitor>();
        var first = new TaskCompletionSource<SystemSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.SnapshotUpdated += (_, s) => first.TrySetResult(s);

        monitor.Start();
        var snapshot = await first.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("Fake Linux", monitor.StaticInfo.OsName);
        Assert.Equal(2048UL * 1024, snapshot.MemoryTotalBytes);
        Assert.Equal(58, snapshot.CpuTemperature);
        Assert.Null(snapshot.GpuPercent);
        Assert.Empty(snapshot.Disks);
    }
}
