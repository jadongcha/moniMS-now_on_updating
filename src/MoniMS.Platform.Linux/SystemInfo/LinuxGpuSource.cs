using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>
/// AMD는 sysfs, NVIDIA는 NVML. 인텔은 권한 없이 읽을 사용률이 없어서 "unavailable"로 둔다.
/// 여러 GPU가 있으면 가장 바쁜 것을 보여 준다.
/// </summary>
internal sealed class LinuxGpuSource(string root, NvmlGpuReader nvml) : IGpuUsageSource
{
    private IReadOnlyList<DrmCard> _amdCards = [];

    public void Initialize() => _amdCards = DrmCards.Read(root).Where(c => c.VendorId == DrmCards.AmdVendor).ToList();

    public GpuUsage Read()
    {
        var candidates = new List<(double Percent, ulong? Memory)>();
        foreach (var card in _amdCards)
        {
            if (card.IsSleeping)
                candidates.Add((0, null));
            else if (SysFs.ReadLong(Path.Combine(card.DevicePath, "gpu_busy_percent")) is { } busy)
                candidates.Add((busy, ReadMemory(card)));
        }

        if (nvml.AllCardsSleeping)
            candidates.Add((0, null));
        foreach (var gpu in nvml.Read())
        {
            if (gpu.Percent is { } percent)
                candidates.Add((percent, gpu.MemoryUsedBytes));
        }

        if (candidates.Count == 0)
            return new GpuUsage(null, null, false);

        var (busiest, memory) = candidates.OrderByDescending(c => c.Percent).ThenByDescending(c => c.Memory.HasValue).First();
        return new GpuUsage(Math.Clamp(busiest, 0, 100), memory, false);
    }

    private static ulong? ReadMemory(DrmCard card) =>
        SysFs.ReadLong(Path.Combine(card.DevicePath, "mem_info_vram_used")) is { } used and >= 0 ? (ulong)used : null;
}
