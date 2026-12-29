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

    private sealed class FakeDisks(params DiskUsage[] disks) : IDiskSource
    {
        public int Reads { get; private set; }

        public IReadOnlyList<DiskUsage> Read()
        {
            Reads++;
            return disks;
        }
    }

    private sealed class FakeSensors(params SensorReading[] readings) : ISensorSource
    {
        public int Reads { get; private set; }

        public IReadOnlyList<SensorReading> Read()
        {
            Reads++;
            return readings;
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
        return new SystemMonitor(cpu, new FakeGpu(calls, gpu), new FakeMemory(), new FakeStatic(calls), new FakeDisks(), new FakeSensors());
    }

    private static SystemMonitor Create(IDiskSource disks, ISensorSource sensors) =>
        new(new FakeCpu([]), new FakeGpu([], new GpuUsage(null, null, false)), new FakeMemory(), new FakeStatic([]), disks, sensors);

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

    [Fact]
    public async Task Snapshot_contains_disks_and_sensors_from_the_sources()
    {
        var disk = new DiskUsage("/", "", 100, 40);
        var sensor = new SensorReading("nvme Composite", SensorKind.Temperature, 41);
        using var monitor = Create(new FakeDisks(disk), new FakeSensors(sensor));

        var s = await FirstSnapshotAsync(monitor);

        Assert.Equal([disk], s.Disks);
        Assert.Equal([sensor], s.Sensors);
    }

    [Fact]
    public async Task Disks_and_sensors_are_read_every_fifth_tick()
    {
        var disks = new FakeDisks();
        var sensors = new FakeSensors();
        using var monitor = Create(disks, sensors);
        monitor.Interval = TimeSpan.FromMilliseconds(1);
        var sixth = new TaskCompletionSource<(int Disks, int Sensors)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var snapshots = 0;
        monitor.SnapshotUpdated += (_, _) =>
        {
            if (++snapshots == 6)
                sixth.TrySetResult((disks.Reads, sensors.Reads));
        };

        monitor.Start();

        Assert.Equal((2, 2), await sixth.Task.WaitAsync(Timeout)); // 0번째, 5번째 틱
    }

    private static SystemSnapshot SnapshotWith(params SensorReading[] sensors) => new(
        DateTimeOffset.Now, 0, 0, 0, null, null, [], null, TimeSpan.Zero, sensors);

    [Fact]
    public void Temperatures_are_the_hottest_sensor_of_each_role()
    {
        var s = SnapshotWith(
            new SensorReading("coretemp Package id 0", SensorKind.Temperature, 50, SensorRole.Cpu),
            new SensorReading("coretemp Package id 1", SensorKind.Temperature, 60, SensorRole.Cpu),
            new SensorReading("amdgpu edge", SensorKind.Temperature, 70, SensorRole.Gpu),
            new SensorReading("nvme Composite", SensorKind.Temperature, 90));

        Assert.Equal(60, s.CpuTemperature);
        Assert.Equal(70, s.GpuTemperature);
    }

    [Fact]
    public void Temperatures_are_null_without_a_matching_sensor()
    {
        var s = SnapshotWith(
            new SensorReading("nvme Composite", SensorKind.Temperature, 40),
            new SensorReading("nct6775 fan1", SensorKind.Fan, 1200, SensorRole.Cpu));

        Assert.Null(s.CpuTemperature);
        Assert.Null(s.GpuTemperature);
    }
}
