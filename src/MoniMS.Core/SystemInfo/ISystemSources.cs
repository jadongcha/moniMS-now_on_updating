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

/// <summary>위젯에 보여 줄 대표 온도인지. 어떤 센서가 대표인지는 드라이버 이름을 아는 OS별 구현이 정한다.</summary>
public enum SensorRole
{
    Other,
    Cpu,
    Gpu,
}

/// <param name="Value">온도는 ℃, 팬은 RPM.</param>
public readonly record struct SensorReading(string Name, SensorKind Kind, double Value, SensorRole Role = SensorRole.Other);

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

/// <summary>위젯에 보여 줄 디스크 목록. 어떤 디스크를 보여 줄지는 OS마다 다르다.</summary>
public interface IDiskSource
{
    IReadOnlyList<DiskUsage> Read();
}

/// <summary>온도·팬 센서. 읽을 수 있는 센서가 없으면 빈 목록.</summary>
public interface ISensorSource
{
    IReadOnlyList<SensorReading> Read();
}
