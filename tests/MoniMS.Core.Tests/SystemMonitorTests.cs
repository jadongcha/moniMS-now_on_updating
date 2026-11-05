using MoniMS.Core.SystemInfo;

namespace MoniMS.Core.Tests;

public class SystemMonitorTests
{
    private const ulong GiB = 1024UL * 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static readonly StaticSystemInfo StaticInfo = new(
        "pc", "me", "Test OS", "1", "1.0", "Test CPU", 4, "Test board", [], 8 * GiB);

    private sealed class FakeCpu(List<string> calls, ManualResetEventSlim? gate = null) : ICpuUsageSource
    {
        public int? InitThread { get; private set; }

        public void Initialize()
        {
            InitThread = Environment.CurrentManagedThreadId;
            Record(calls, "cpu.init");
            gate?.Wait(Timeout);
        }

        public double Read() => 12.5;
    }

    private sealed class FakeGpu(List<string> calls, GpuUsage usage) : IGpuUsageSource
    {
        public void Initialize() => Record(calls, "gpu.init");

        public GpuUsage Read() => usage;
    }

    private sealed class FakeMemory : IMemoryInfoSource
    {
        public MemoryInfo Read() => new(8 * GiB, 3 * GiB);
    }

    private sealed class FakeStatic(List<string> calls) : IStaticInfoSource
    {
        public StaticSystemInfo Read()
        {
            Record(calls, "static.read");
            return StaticInfo;
        }
    }

    private static void Record(List<string> calls, string call)
    {
        lock (calls)
            calls.Add(call);
    }

    private static SystemMonitor Create(List<string> calls, GpuUsage gpu, ManualResetEventSlim? gate, out FakeCpu cpu)
    {
        cpu = new FakeCpu(calls, gate);
        return new SystemMonitor(cpu, new FakeGpu(calls, gpu), new FakeMemory(), new FakeStatic(calls));
    }

    private static async Task<SystemSnapshot> FirstSnapshotAsync(SystemMonitor monitor)
    {
        var first = new TaskCompletionSource<SystemSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.SnapshotUpdated += (_, s) => first.TrySetResult(s);
        monitor.Start();
        return await first.Task.WaitAsync(Timeout);
    }

    [Fact]
    public async Task Snapshot_is_built_from_the_sources()
    {
        using var monitor = Create([], new GpuUsage(40, 1024, true), null, out _);

        var s = await FirstSnapshotAsync(monitor);

        Assert.Equal(12.5, s.CpuPercent);
        Assert.Equal(5 * GiB, s.MemoryUsedBytes);
        Assert.Equal(8 * GiB, s.MemoryTotalBytes);
        Assert.Equal(40, s.GpuPercent);
        Assert.Equal(1024UL, s.GpuMemoryUsedBytes);
        Assert.True(s.GpuMemoryShared);
    }

    [Fact]
    public async Task Missing_gpu_counters_stay_null_in_the_snapshot()
    {
        using var monitor = Create([], new GpuUsage(null, null, false), null, out _);

        var s = await FirstSnapshotAsync(monitor);

        Assert.Null(s.GpuPercent);
        Assert.Null(s.GpuMemoryUsedBytes);
        Assert.False(s.GpuMemoryShared);
    }

    [Fact]
    public async Task Start_returns_while_sources_are_still_initializing()
    {
        using var gate = new ManualResetEventSlim();
        using var monitor = Create([], new GpuUsage(null, null, false), gate, out _);
        var first = new TaskCompletionSource<SystemSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.SnapshotUpdated += (_, s) => first.TrySetResult(s);

        monitor.Start(); // UI 스레드에서 부르므로 초기화를 기다리면 안 된다
        Assert.Null(monitor.Latest);

        gate.Set();
        await first.Task.WaitAsync(Timeout);
        Assert.NotNull(monitor.Latest);
    }

    [Fact]
    public async Task Sources_are_initialized_once_before_the_first_read()
    {
        var calls = new List<string>();
        using var monitor = Create(calls, new GpuUsage(null, null, false), null, out var cpu);

        await FirstSnapshotAsync(monitor);
        monitor.Stop();

        Assert.Equal(["cpu.init", "gpu.init", "static.read"], calls);
        Assert.NotEqual(Environment.CurrentManagedThreadId, cpu.InitThread);
    }
}
