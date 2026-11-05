using System.Globalization;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>
/// /sys/class/hwmon의 온도·팬을 읽고, 위젯에 보여 줄 CPU·GPU 대표 온도를 고른다. 일반 사용자 권한으로 읽을 수 있다.
/// </summary>
internal static class HwmonReader
{
    private const double MinCelsius = -40;
    private const double MaxCelsius = 150;
    private const long MaxFanRpm = 30000; // 일부 칩은 읽기 실패를 65535로 알린다
    private const double MillidegreesPerDegree = 1000;

    /// <summary>
    /// 앞에 있을수록 정확한 값이다. acpitz는 메인보드 값이고 고정된 숫자를 내기도 해서 일부러 뺐다.
    /// 틀린 온도를 보여 주느니 줄을 숨긴다.
    /// </summary>
    private static readonly string[] CpuDrivers = ["coretemp", "k10temp", "zenpower", "cpu_thermal"];

    private static readonly HashSet<string> GpuDrivers = new(StringComparer.Ordinal) { "amdgpu", "radeon", "nouveau", "i915", "xe" };

    private sealed class Temperature(string label, double celsius)
    {
        public string Label { get; } = label;
        public double Celsius { get; } = celsius;
        public SensorRole Role { get; set; }
    }

    private sealed record Chip(string Driver, List<Temperature> Temperatures, List<SensorReading> Fans);

    public static List<SensorReading> Read(string root)
    {
        var chips = new List<Chip>();
        foreach (var directory in SysFs.Directories(Path.Combine(root, "sys", "class", "hwmon")))
        {
            if (!SysFs.IsSleeping(Path.Combine(directory, "device")))
                chips.Add(ReadChip(directory));
        }

        MarkCpu(chips);
        foreach (var chip in chips.Where(c => GpuDrivers.Contains(c.Driver)))
        {
            if (ChooseGpu(chip) is { } main)
                main.Role = SensorRole.Gpu;
        }

        var result = new List<SensorReading>();
        foreach (var chip in chips)
        {
            result.AddRange(chip.Temperatures.Select(t =>
                new SensorReading($"{chip.Driver} {t.Label}", SensorKind.Temperature, t.Celsius, t.Role)));
            result.AddRange(chip.Fans);
        }
        return result;
    }

    private static Chip ReadChip(string directory)
    {
        var driver = SysFs.ReadTrimmed(Path.Combine(directory, "name")) ?? Path.GetFileName(directory);
        var temperatures = new List<Temperature>();
        foreach (var n in InputNumbers(directory, "temp"))
        {
            // 읽기에 실패한 센서는 그 값만 버린다 (드라이버가 EIO나 ENODATA를 돌려주는 일이 있다)
            if (SysFs.ReadLong(Path.Combine(directory, $"temp{n}_input")) is not { } millidegrees)
                continue;
            var celsius = millidegrees / MillidegreesPerDegree;
            if (celsius is >= MinCelsius and <= MaxCelsius)
                temperatures.Add(new Temperature(Label(directory, "temp", n), celsius));
        }

        var fans = new List<SensorReading>();
        foreach (var n in InputNumbers(directory, "fan"))
        {
            if (SysFs.ReadLong(Path.Combine(directory, $"fan{n}_input")) is { } rpm and >= 0 and <= MaxFanRpm)
                fans.Add(new SensorReading($"{driver} {Label(directory, "fan", n)}", SensorKind.Fan, rpm));
        }
        return new Chip(driver, temperatures, fans);
    }

    private static string Label(string directory, string kind, int n) =>
        SysFs.ReadTrimmed(Path.Combine(directory, $"{kind}{n}_label")) ?? $"{kind}{n}";

    /// <summary>"temp2_input", "temp10_input" → 2, 10. 파일 이름순이면 10이 2보다 앞에 오므로 숫자로 정렬한다.</summary>
    private static List<int> InputNumbers(string directory, string kind)
    {
        const string suffix = "_input";
        var numbers = new List<int>();
        foreach (var file in SysFs.Files(directory, $"{kind}*{suffix}"))
        {
            var name = Path.GetFileName(file);
            if (int.TryParse(name.AsSpan(kind.Length, name.Length - kind.Length - suffix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                numbers.Add(n);
        }
        numbers.Sort();
        return numbers;
    }

    /// <summary>우선순위가 가장 높은 드라이버 하나만 고른다. 여러 소켓이면 칩이 여럿이라 그 드라이버의 칩을 모두 본다.</summary>
    private static void MarkCpu(List<Chip> chips)
    {
        foreach (var driver in CpuDrivers)
        {
            var chosen = chips.Where(c => c.Driver == driver).SelectMany(ChooseCpu).ToList();
            if (chosen.Count == 0)
                continue;
            foreach (var temperature in chosen)
                temperature.Role = SensorRole.Cpu;
            return;
        }
    }

    private static IEnumerable<Temperature> ChooseCpu(Chip chip)
    {
        var all = chip.Temperatures;
        switch (chip.Driver)
        {
            case "coretemp":
                var packages = all.Where(t => t.Label.StartsWith("Package id", StringComparison.Ordinal)).ToList();
                return packages.Count > 0 ? packages : all.Where(t => t.Label.StartsWith("Core ", StringComparison.Ordinal));
            case "k10temp" or "zenpower":
                // Tctl은 팬 제어용이라 실제보다 높게 나오는 CPU가 있다. Tdie가 있으면 그쪽이 실제 온도다
                return (Find(chip, "Tdie") ?? Find(chip, "Tctl")) is { } die ? [die] : all;
            default:
                return all.Take(1);
        }
    }

    private static Temperature? ChooseGpu(Chip chip) =>
        Find(chip, "edge") ?? Find(chip, "pkg") ?? chip.Temperatures.FirstOrDefault();

    private static Temperature? Find(Chip chip, string label) => chip.Temperatures.Find(t => t.Label == label);
}
