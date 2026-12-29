using System.Globalization;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>OS·하드웨어 이름. 없는 값은 오류 없이 자리표시자로 둔다 (WSL과 가상 머신에는 DMI나 GPU가 없을 수 있다).</summary>
internal sealed class LinuxStaticInfoSource(string root, IMemoryInfoSource memory, NvmlGpuReader nvml) : IStaticInfoSource
{
    public StaticSystemInfo Read() => new(
        ComputerName: Environment.MachineName,
        UserName: Environment.UserName,
        OsName: ReadOsName(),
        OsDisplayVersion: "", // PRETTY_NAME에 버전이 들어 있다
        OsBuild: SysFs.ReadTrimmed(Path.Combine(root, "proc", "sys", "kernel", "osrelease")) ?? "",
        CpuName: ReadCpuName(),
        LogicalProcessors: Environment.ProcessorCount,
        Motherboard: ReadMotherboard(),
        Gpus: ReadGpus(),
        TotalMemoryBytes: memory.Read().TotalBytes);

    private string ReadOsName()
    {
        var text = SysFs.ReadText(Path.Combine(root, "etc", "os-release"))
                   ?? SysFs.ReadText(Path.Combine(root, "usr", "lib", "os-release"));
        foreach (var line in (text ?? "").Split('\n'))
        {
            if (line.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))
                return line["PRETTY_NAME=".Length..].Trim().Trim('"', '\'');
        }
        return "Linux";
    }

    private string ReadCpuName()
    {
        foreach (var line in (SysFs.ReadText(Path.Combine(root, "proc", "cpuinfo")) ?? "").Split('\n'))
        {
            if (!line.StartsWith("model name", StringComparison.Ordinal))
                continue;
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0)
                return line[(colon + 1)..].Trim();
        }
        return "Unknown CPU";
    }

    private string ReadMotherboard()
    {
        var dmi = Path.Combine(root, "sys", "class", "dmi", "id");
        var name = $"{SysFs.ReadTrimmed(Path.Combine(dmi, "board_vendor"))} {SysFs.ReadTrimmed(Path.Combine(dmi, "board_name"))}".Trim();
        return name.Length > 0 ? name : "Unknown";
    }

    private List<GpuAdapterInfo> ReadGpus()
    {
        var list = new List<GpuAdapterInfo>();
        var nvidia = nvml.Read(); // 자는 카드면 비어 있고, 그때는 DRM의 이름을 쓴다
        foreach (var card in DrmCards.Read(root))
        {
            if ((card.VendorId == DrmCards.NvidiaVendor && nvidia.Count > 0) || list.Any(g => g.Name == card.Name))
                continue;
            // 총 VRAM 크기는 드라이버가 들고 있는 고정 값이지만, 그래도 자는 GPU의 파일은 건드리지 않는다
            var vram = card.IsSleeping ? null : SysFs.ReadTrimmed(Path.Combine(card.DevicePath, "mem_info_vram_total"));
            list.Add(new GpuAdapterInfo(card.Name,
                ulong.TryParse(vram, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ? bytes : 0));
        }
        foreach (var gpu in nvidia)
        {
            if (list.All(g => g.Name != gpu.Name))
                list.Add(new GpuAdapterInfo(gpu.Name, gpu.MemoryTotalBytes));
        }
        return list;
    }
}
