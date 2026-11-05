using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>hwmon + NVML. NVIDIA 독점 드라이버는 hwmon을 만들지 않아서 온도를 NVML에서 따로 가져온다.</summary>
internal sealed class LinuxSensorSource(string root, NvmlGpuReader nvml) : ISensorSource
{
    public IReadOnlyList<SensorReading> Read()
    {
        var readings = HwmonReader.Read(root);
        foreach (var gpu in nvml.Read())
        {
            if (gpu.Temperature is { } celsius)
                readings.Add(new SensorReading(gpu.Name, SensorKind.Temperature, celsius, SensorRole.Gpu));
        }
        return readings;
    }
}
