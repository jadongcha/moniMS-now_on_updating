using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MoniMS.Core.SystemInfo;

public sealed class SystemMonitor : ISystemMonitor
{
    private readonly ILogger<SystemMonitor> _logger;
    private readonly Lazy<StaticSystemInfo> _static;
    private readonly ICpuUsageSource _cpu;
    private readonly IGpuUsageSource _gpu;
    private readonly IMemoryInfoSource _memory;
    private readonly NetworkProvider _network = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _tick;
    private bool _initialized;

    public SystemMonitor(ICpuUsageSource cpu, IGpuUsageSource gpu, IMemoryInfoSource memory, IStaticInfoSource staticInfo,
        ILogger<SystemMonitor>? logger = null)
    {
        _cpu = cpu;
        _gpu = gpu;
        _memory = memory;
        _static = new Lazy<StaticSystemInfo>(staticInfo.Read);
        _logger = logger ?? NullLogger<SystemMonitor>.Instance;
    }

    public StaticSystemInfo StaticInfo => _static.Value;

    public SystemSnapshot? Latest { get; private set; }

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(1);

    public event EventHandler<SystemSnapshot>? SnapshotUpdated;

    public void Start()
    {
        if (_loop is not null)
            return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
        _loop = null;
        _cts?.Dispose();
        _cts = null;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // 성능 카운터 초기화는 수백 ms가 걸려서 백그라운드에서 수행
        if (!_initialized)
        {
            _cpu.Initialize();
            _gpu.Initialize();
            _initialized = true;
        }
        _ = _static.Value;

        IReadOnlyList<DiskUsage> disks = [];
        while (!ct.IsCancellationRequested)
        {
            try
            {
                // 디스크는 자주 바뀌지 않으므로 5틱마다 갱신
                if (_tick++ % 5 == 0)
                    disks = ReadDisks();

                var snapshot = Sample(disks);
                Latest = snapshot;
                SnapshotUpdated?.Invoke(this, snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sample system info");
            }

            try
            {
                await Task.Delay(Interval, ct).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private SystemSnapshot Sample(IReadOnlyList<DiskUsage> disks)
    {
        var mem = _memory.Read();
        var gpu = _gpu.Read();

        return new SystemSnapshot(
            Timestamp: DateTimeOffset.Now,
            CpuPercent: _cpu.Read(),
            MemoryUsedBytes: mem.TotalBytes - mem.AvailableBytes,
            MemoryTotalBytes: mem.TotalBytes,
            GpuPercent: gpu.Percent,
            GpuMemoryUsedBytes: gpu.MemoryUsedBytes,
            Disks: disks,
            Network: _network.Read(),
            Uptime: TimeSpan.FromMilliseconds(Environment.TickCount64),
            GpuMemoryShared: gpu.MemoryShared);
    }

    private static List<DiskUsage> ReadDisks()
    {
        var result = new List<DiskUsage>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    result.Add(new DiskUsage(d.Name.TrimEnd('\\'), d.VolumeLabel, (ulong)d.TotalSize, (ulong)d.TotalFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 읽을 수 없는 드라이브는 건너뛴다 (리눅스의 권한 없는 마운트 등)
            }
        }
        return result;
    }

    public void Dispose()
    {
        Stop();
        _network.Dispose();
    }
}
