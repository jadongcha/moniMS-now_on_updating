namespace MoniMS.Core.SystemInfo;

/// <summary>센서를 읽지 못하는 OS용 빈 구현.</summary>
public sealed class NullSensorSource : ISensorSource
{
    public IReadOnlyList<SensorReading> Read() => [];
}
