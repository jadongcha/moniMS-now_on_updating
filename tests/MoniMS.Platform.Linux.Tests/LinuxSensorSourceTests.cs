using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class LinuxSensorSourceTests
{
    /// <param name="temps">온도 파일 번호 순서대로 (라벨, 밀리도). 라벨이 null이면 라벨 파일을 만들지 않는다.</param>
    private static FakeRoot AddChip(FakeRoot root, string hwmon, string driver, params (string? Label, string Value)[] temps)
    {
        var dir = $"sys/class/hwmon/{hwmon}";
        root.Write($"{dir}/name", driver + "\n");
        for (var i = 0; i < temps.Length; i++)
        {
            root.Write($"{dir}/temp{i + 1}_input", temps[i].Value + "\n");
            if (temps[i].Label is { } label)
                root.Write($"{dir}/temp{i + 1}_label", label + "\n");
        }
        return root;
    }

    private static List<SensorReading> Read(FakeRoot root, FakeNvml? nvml = null) =>
        new LinuxSensorSource(root.Root, new NvmlGpuReader(root.Root, nvml ?? new FakeNvml())).Read().ToList();

    private static string[] WithRole(IEnumerable<SensorReading> readings, SensorRole role) =>
        readings.Where(r => r.Role == role).Select(r => r.Name).ToArray();

    [Fact]
    public void No_hwmon_gives_an_empty_list()
    {
        using var root = new FakeRoot();

        Assert.Empty(Read(root));
    }

    [Fact]
    public void Wsl2_battery_chips_without_temperatures_give_an_empty_list()
    {
        using var root = new FakeRoot()
            .Write("sys/class/hwmon/hwmon0/name", "BAT1\n")
            .Write("sys/class/hwmon/hwmon0/in0_input", "11000\n")
            .Write("sys/class/hwmon/hwmon1/name", "AC1\n");

        Assert.Empty(Read(root));
    }

    [Fact]
    public void Temperature_is_converted_from_millidegrees_and_named_after_the_label()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "nvme", ("Composite", "41850"));

        Assert.Equal([new SensorReading("nvme Composite", SensorKind.Temperature, 41.85)], Read(root));
    }

    [Fact]
    public void Temperature_without_a_label_is_named_after_its_file()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "nct6775", (null, "30000"));

        Assert.Equal("nct6775 temp1", Assert.Single(Read(root)).Name);
    }

    [Fact]
    public void Fans_are_read_in_rpm()
    {
        using var root = new FakeRoot()
            .Write("sys/class/hwmon/hwmon0/name", "nct6775\n")
            .Write("sys/class/hwmon/hwmon0/fan1_input", "1250\n")
            .Write("sys/class/hwmon/hwmon0/fan2_label", "Pump\n")
            .Write("sys/class/hwmon/hwmon0/fan2_input", "0\n");

        Assert.Equal(
            [new SensorReading("nct6775 fan1", SensorKind.Fan, 1250), new SensorReading("nct6775 Pump", SensorKind.Fan, 0)],
            Read(root));
    }

    [Fact]
    public void Sensors_are_in_numeric_order()
    {
        using var root = new FakeRoot().Write("sys/class/hwmon/hwmon0/name", "chip\n");
        foreach (var i in new[] { 10, 2, 1 })
            root.Write($"sys/class/hwmon/hwmon0/temp{i}_input", "30000\n");

        Assert.Equal(["chip temp1", "chip temp2", "chip temp10"], Read(root).Select(r => r.Name));
    }

    [Theory]
    [InlineData("not a number")]
    [InlineData("151000")]
    [InlineData("-41000")]
    public void Unusable_temperatures_are_dropped(string value)
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "chip", ("bad", value), ("good", "40000"));

        Assert.Equal("chip good", Assert.Single(Read(root)).Name);
    }

    [Theory]
    [InlineData("65535")]
    [InlineData("-1")]
    public void Unusable_fans_are_dropped(string value)
    {
        using var root = new FakeRoot()
            .Write("sys/class/hwmon/hwmon0/name", "chip\n")
            .Write("sys/class/hwmon/hwmon0/fan1_input", value + "\n");

        Assert.Empty(Read(root));
    }

    [Fact]
    public void Intel_cpu_uses_every_package_temperature()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "coretemp", ("Package id 0", "50000"), ("Core 0", "45000"));
        AddChip(root, "hwmon1", "coretemp", ("Package id 1", "52000"), ("Core 0", "47000"));

        Assert.Equal(["coretemp Package id 0", "coretemp Package id 1"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Old_intel_cpu_without_a_package_sensor_uses_its_cores()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "coretemp", ("Core 0", "45000"), ("Core 1", "46000"));

        Assert.Equal(["coretemp Core 0", "coretemp Core 1"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Theory]
    [InlineData("k10temp")]
    [InlineData("zenpower")]
    public void Amd_cpu_prefers_tdie_over_tctl(string driver)
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", driver, ("Tctl", "70000"), ("Tdie", "60000"), ("Tccd1", "55000"));

        Assert.Equal([$"{driver} Tdie"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Amd_cpu_falls_back_to_tctl()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "k10temp", ("Tctl", "70000"), ("Tccd1", "55000"));

        Assert.Equal(["k10temp Tctl"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Amd_cpu_without_known_labels_uses_all_its_temperatures()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "k10temp", (null, "70000"), (null, "55000"));

        Assert.Equal(["k10temp temp1", "k10temp temp2"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Arm_cpu_uses_its_first_temperature()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "cpu_thermal", (null, "48000"), (null, "49000"));

        Assert.Equal(["cpu_thermal temp1"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Only_the_best_cpu_driver_gets_the_role()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "cpu_thermal", (null, "48000"));
        AddChip(root, "hwmon1", "k10temp", ("Tctl", "70000"));
        AddChip(root, "hwmon2", "coretemp", ("Package id 0", "50000"));

        Assert.Equal(["coretemp Package id 0"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Coretemp_without_usable_labels_does_not_block_the_next_driver()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "coretemp", ("Other", "50000"));
        AddChip(root, "hwmon1", "cpu_thermal", (null, "48000"));

        Assert.Equal(["cpu_thermal temp1"], WithRole(Read(root), SensorRole.Cpu));
    }

    [Fact]
    public void Acpi_thermal_zone_is_not_treated_as_the_cpu()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "acpitz", (null, "27800"));

        var reading = Assert.Single(Read(root));

        Assert.Equal(SensorRole.Other, reading.Role);
    }

    [Theory]
    [InlineData("amdgpu", "edge")]
    [InlineData("radeon", "edge")]
    [InlineData("xe", "pkg")]
    [InlineData("i915", "pkg")]
    public void Gpu_uses_its_main_sensor(string driver, string label)
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", driver, ("junction", "80000"), (label, "60000"), ("mem", "70000"));

        Assert.Equal([$"{driver} {label}"], WithRole(Read(root), SensorRole.Gpu));
    }

    [Fact]
    public void Gpu_without_known_labels_uses_its_first_temperature()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "nouveau", (null, "60000"), (null, "61000"));

        Assert.Equal(["nouveau temp1"], WithRole(Read(root), SensorRole.Gpu));
    }

    [Fact]
    public void Each_gpu_gets_its_own_role()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "amdgpu", ("edge", "60000"));
        AddChip(root, "hwmon1", "nouveau", (null, "61000"));

        Assert.Equal(["amdgpu edge", "nouveau temp1"], WithRole(Read(root), SensorRole.Gpu));
    }

    [Fact]
    public void Nvml_temperature_is_a_gpu_reading()
    {
        using var root = new FakeRoot();
        var nvml = new FakeNvml(new NvmlGpu("NVIDIA GeForce RTX 4090", 10, 1, 2, 55));

        Assert.Equal([new SensorReading("NVIDIA GeForce RTX 4090", SensorKind.Temperature, 55, SensorRole.Gpu)], Read(root, nvml));
    }

    [Fact]
    public void Nvml_gpu_without_temperature_adds_nothing()
    {
        using var root = new FakeRoot();

        Assert.Empty(Read(root, new FakeNvml(new NvmlGpu("NVIDIA", 10, 1, 2, null))));
    }

    [Fact]
    public void Sleeping_device_is_not_read()
    {
        using var root = AddChip(new FakeRoot(), "hwmon0", "amdgpu", ("edge", "60000"))
            .Write("sys/class/hwmon/hwmon0/device/power/runtime_status", "suspended\n");

        Assert.Empty(Read(root));
    }

    [Fact]
    public void Real_linux_symlinks_to_hwmon_folders_are_followed()
    {
        if (!OperatingSystem.IsLinux())
            return; // Windows에서는 심볼릭 링크를 만들 권한이 없을 수 있고, 실제 환경도 리눅스뿐이다

        using var root = new FakeRoot()
            .Write("sys/devices/chip/name", "nvme\n")
            .Write("sys/devices/chip/temp1_input", "40000\n");
        var links = Directory.CreateDirectory(Path.Combine(root.Root, "sys", "class", "hwmon"));
        Directory.CreateSymbolicLink(Path.Combine(links.FullName, "hwmon0"), Path.Combine(root.Root, "sys", "devices", "chip"));

        Assert.Equal("nvme temp1", Assert.Single(Read(root)).Name);
    }
}
