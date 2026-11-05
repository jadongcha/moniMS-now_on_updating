namespace MoniMS.Core.SystemInfo;

/// <summary>GPU 사용률과 메모리. 모르는 값은 null이고, 사용률이 null이면 위젯에 "--"와 "unavailable"이 보인다.</summary>
/// <param name="MemoryShared">내장 GPU처럼 공유 메모리 사용량을 보여 주는지.</param>
public readonly record struct GpuUsage(double? Percent, ulong? MemoryUsedBytes, bool MemoryShared);

public readonly record struct MemoryInfo(ulong TotalBytes, ulong AvailableBytes);

public enum SensorKind
{
    Temperature,
    Fan,
}

/// <param name="Value">온도는 ℃, 팬은 RPM.</param>
public readonly record struct SensorReading(string Name, SensorKind Kind, double Value);

/// <summary>CPU 사용률 (0 ~ 100).</summary>
public interface ICpuUsageSource
{
    /// <summary>오래 걸릴 수 있는 준비. 생성자가 아니라 여기서 해야 UI 스레드가 멈추지 않는다. 측정 스레드에서 한 번 부른다.</summary>
    void Initialize();

    double Read();
}

public interface IGpuUsageSource
{
    /// <summary>오래 걸릴 수 있는 준비. 생성자가 아니라 여기서 해야 UI 스레드가 멈추지 않는다. 측정 스레드에서 한 번 부른다.</summary>
    void Initialize();

    GpuUsage Read();
}

public interface IMemoryInfoSource
{
    MemoryInfo Read();
}

/// <summary>OS 이름, 하드웨어 이름처럼 시작할 때 한 번 읽는 정보.</summary>
public interface IStaticInfoSource
{
    StaticSystemInfo Read();
}

/// <summary>온도·팬 센서. 읽을 수 있는 센서가 없으면 빈 목록.</summary>
public interface ISensorSource
{
    IReadOnlyList<SensorReading> Read();
}
