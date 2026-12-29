using MoniMS.Core.SystemInfo;

namespace MoniMS.Core.Tests;

public class DiagnosticReportTests
{
    private const ulong GiB = 1024UL * 1024 * 1024;

    private static readonly StaticSystemInfo Info = new(
        "pc", "me", "Ubuntu 24.04.4 LTS", "", "6.6.87", "Test CPU", 8, "Unknown",
        [new GpuAdapterInfo("AMD GPU", 8 * GiB), new GpuAdapterInfo("Intel GPU", 0)], 16 * GiB);

    private static SystemSnapshot Snapshot(double? gpu = null, ulong? vram = null, NetworkStatus? network = null,
        IReadOnlyList<DiskUsage>? disks = null, IReadOnlyList<SensorReading>? sensors = null) => new(
        DateTimeOffset.Now, 12.4, 4 * GiB, 16 * GiB, gpu, vram, disks ?? [], network,
        new TimeSpan(1, 2, 3, 0), sensors ?? []);

    private static string[] Lines(string report) => report.Split('\n', StringSplitOptions.TrimEntries);

    [Fact]
    public void Shows_static_info_and_current_usage()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot()));

        Assert.Contains("OS          Ubuntu 24.04.4 LTS", lines);
        Assert.Contains("Build       6.6.87", lines);
        Assert.Contains("CPU         Test CPU (8 threads)", lines);
        Assert.Contains("Board       Unknown", lines);
        Assert.Contains("CPU usage   12%", lines);
        Assert.Contains("RAM         4.0 GB / 16.0 GB (25%)", lines);
        Assert.Contains("Uptime      1 day, 2 hours, 3 mins", lines);
    }

    [Fact]
    public void Lists_gpus_with_their_memory()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot()));

        Assert.Contains("GPU         AMD GPU (8.0 GB)", lines);
        Assert.Contains("GPU         Intel GPU", lines);
    }

    [Fact]
    public void Missing_values_are_reported_instead_of_left_out()
    {
        var info = Info with { Gpus = [] };

        var lines = Lines(DiagnosticReport.Build(info, Snapshot()));

        Assert.Contains("GPU         none", lines);
        Assert.Contains("GPU usage   unavailable", lines);
        Assert.Contains("Disks       none", lines);
        Assert.Contains("Network     offline", lines);
        Assert.Contains("Sensors     none", lines);
    }

    [Fact]
    public void Shows_gpu_usage_with_vram()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot(gpu: 30, vram: 2 * GiB)));

        Assert.Contains("GPU usage   30%, VRAM 2.0 GB", lines);
    }

    [Fact]
    public void Lists_each_disk()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot(disks:
            [new DiskUsage("/", "", 100 * GiB, 60 * GiB), new DiskUsage("/data", "", 200 * GiB, 200 * GiB)])));

        Assert.Contains("Disk        / 40.0 GB / 100.0 GB", lines);
        Assert.Contains("Disk        /data 0 B / 200.0 GB", lines);
    }

    [Fact]
    public void Shows_the_network()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot(network: new NetworkStatus("eth0", "172.20.0.2", "172.20.0.1", 0, 0))));

        Assert.Contains("Network     eth0, 172.20.0.2, gateway 172.20.0.1", lines);
    }

    [Fact]
    public void Lists_every_sensor_and_marks_the_chosen_temperatures()
    {
        var lines = Lines(DiagnosticReport.Build(Info, Snapshot(sensors:
        [
            new SensorReading("coretemp Package id 0", SensorKind.Temperature, 58.4, SensorRole.Cpu),
            new SensorReading("amdgpu edge", SensorKind.Temperature, 61, SensorRole.Gpu),
            new SensorReading("nvme Composite", SensorKind.Temperature, 40),
            new SensorReading("nct6775 fan1", SensorKind.Fan, 1250),
        ])));

        Assert.Contains("Sensor      coretemp Package id 0: 58°C [CPU]", lines);
        Assert.Contains("Sensor      amdgpu edge: 61°C [GPU]", lines);
        Assert.Contains("Sensor      nvme Composite: 40°C", lines);
        Assert.Contains("Sensor      nct6775 fan1: 1250 RPM", lines);
    }
}
