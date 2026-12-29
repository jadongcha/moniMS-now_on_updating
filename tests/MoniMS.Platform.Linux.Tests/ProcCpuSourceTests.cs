using MoniMS.Platform.Linux.SystemInfo;

namespace MoniMS.Platform.Linux.Tests;

public class ProcCpuSourceTests
{
    private const string StatPath = "proc/stat";

    /// <summary>순서: user nice system idle iowait irq softirq steal guest guest_nice.</summary>
    private static string Stat(long user, long idle, long iowait = 0, long guest = 0) =>
        $"cpu  {user} 0 0 {idle} {iowait} 0 0 0 {guest} 0\ncpu0 {user} 0 0 {idle} {iowait} 0 0 0 {guest} 0\nintr 1 2 3\n";

    [Fact]
    public void First_read_is_zero_because_there_is_nothing_to_compare_with()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900));

        Assert.Equal(0, new ProcCpuSource(root.Root).Read());
    }

    [Fact]
    public void Usage_comes_from_the_difference_between_two_reads()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900));
        var cpu = new ProcCpuSource(root.Root);
        cpu.Read();

        root.Write(StatPath, Stat(130, 970)); // busy 30, idle 70

        Assert.Equal(30, cpu.Read(), precision: 6);
    }

    [Fact]
    public void Iowait_counts_as_idle()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900, iowait: 50));
        var cpu = new ProcCpuSource(root.Root);
        cpu.Read();

        root.Write(StatPath, Stat(110, 950, iowait: 90)); // busy 10, idle 50, iowait 40

        Assert.Equal(10, cpu.Read(), precision: 6);
    }

    [Fact]
    public void Guest_time_is_not_counted_twice()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900));
        var cpu = new ProcCpuSource(root.Root);
        cpu.Read();

        // guest 10은 user 50 안에 이미 들어 있다. 합계에 더하면 분모가 110이 되어 45.45%가 나온다
        root.Write(StatPath, Stat(150, 950, guest: 10));

        Assert.Equal(50, cpu.Read(), precision: 6);
    }

    [Fact]
    public void Counters_going_backwards_read_as_zero()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900, iowait: 50));
        var cpu = new ProcCpuSource(root.Root);
        cpu.Read();

        root.Write(StatPath, Stat(150, 900, iowait: 10)); // iowait는 커널에서 줄어들 수 있다

        Assert.Equal(0, cpu.Read());
    }

    [Fact]
    public void Unreadable_file_keeps_the_last_value()
    {
        using var root = new FakeRoot().Write(StatPath, Stat(100, 900));
        var cpu = new ProcCpuSource(root.Root);
        cpu.Read();
        root.Write(StatPath, Stat(130, 970));
        cpu.Read();

        root.Delete(StatPath);

        Assert.Equal(30, cpu.Read(), precision: 6);
    }

    [Fact]
    public void Malformed_file_keeps_the_last_value()
    {
        using var root = new FakeRoot().Write(StatPath, "not a stat file\n");

        Assert.Equal(0, new ProcCpuSource(root.Root).Read());
    }
}
