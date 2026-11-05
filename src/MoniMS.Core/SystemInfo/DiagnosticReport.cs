using System.Globalization;
using System.Text;

namespace MoniMS.Core.SystemInfo;

/// <summary>진단 명령이 출력하는 글. 어떤 값이 없는지도 알 수 있도록 없는 값은 빼지 않고 적는다.</summary>
public static class DiagnosticReport
{
    private const int LabelWidth = 12;

    public static string Build(StaticSystemInfo info, SystemSnapshot snapshot)
    {
        var report = new StringBuilder();
        void Line(string label, string value) => report.Append(label.PadRight(LabelWidth)).Append(value).Append('\n');

        Line("OS", string.IsNullOrEmpty(info.OsDisplayVersion) ? info.OsName : $"{info.OsName} {info.OsDisplayVersion}");
        Line("Build", info.OsBuild);
        Line("CPU", $"{info.CpuName} ({info.LogicalProcessors} threads)");
        Line("Board", info.Motherboard);
        if (info.Gpus.Count == 0)
            Line("GPU", "none");
        foreach (var gpu in info.Gpus)
            Line("GPU", gpu.DedicatedMemoryBytes > 0 ? $"{gpu.Name} ({Format.Bytes(gpu.DedicatedMemoryBytes)})" : gpu.Name);

        Line("CPU usage", Percent(snapshot.CpuPercent));
        Line("RAM", $"{Format.Bytes(snapshot.MemoryUsedBytes)} / {Format.Bytes(snapshot.MemoryTotalBytes)} ({Percent(snapshot.MemoryPercent)})");
        Line("GPU usage", GpuUsage(snapshot));

        if (snapshot.Disks.Count == 0)
            Line("Disks", "none");
        foreach (var disk in snapshot.Disks)
            Line("Disk", $"{disk.Name} {Format.Bytes(disk.UsedBytes)} / {Format.Bytes(disk.TotalBytes)}");

        Line("Network", Network(snapshot.Network));
        Line("Uptime", Format.Uptime(snapshot.Uptime));

        if (snapshot.Sensors.Count == 0)
            Line("Sensors", "none");
        foreach (var sensor in snapshot.Sensors)
            Line("Sensor", Sensor(sensor));

        return report.ToString();
    }

    private static string Percent(double value) => value.ToString("0", CultureInfo.InvariantCulture) + "%";

    private static string GpuUsage(SystemSnapshot s)
    {
        if (s.GpuPercent is not { } percent)
            return "unavailable";
        return s.GpuMemoryUsedBytes is { } used ? $"{Percent(percent)}, VRAM {Format.Bytes(used)}" : Percent(percent);
    }

    private static string Network(NetworkStatus? n)
    {
        if (n is null)
            return "offline";
        var address = $"{n.AdapterName}, {n.LocalIPv4 ?? "no IPv4"}";
        return n.Gateway is null ? address : $"{address}, gateway {n.Gateway}";
    }

    private static string Sensor(SensorReading s)
    {
        var value = s.Kind == SensorKind.Fan
            ? s.Value.ToString("0", CultureInfo.InvariantCulture) + " RPM"
            : Format.Temperature(s.Value);
        var role = s.Role switch
        {
            SensorRole.Cpu => " [CPU]",
            SensorRole.Gpu => " [GPU]",
            _ => "",
        };
        return $"{s.Name}: {value}{role}";
    }
}
