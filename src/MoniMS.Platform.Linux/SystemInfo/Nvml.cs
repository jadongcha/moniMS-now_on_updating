using System.Runtime.InteropServices;
using System.Text;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>모르는 값은 null. NVIDIA 독점 드라이버는 hwmon을 만들지 않아서 온도도 여기서 읽는다.</summary>
internal readonly record struct NvmlGpu(string Name, double? Percent, ulong? MemoryUsedBytes, ulong MemoryTotalBytes, double? Temperature);

internal interface INvml
{
    /// <summary>라이브러리나 드라이버가 없으면 빈 목록. 필요하면 연결을 연다.</summary>
    IReadOnlyList<NvmlGpu> Read();

    /// <summary>연결을 닫는다. 다음 Read가 다시 연다.</summary>
    void Close();
}

/// <summary>
/// NVML을 언제 불러도 되는지 정한다.
/// - 자는 GPU에 NVML을 부르면 깨어나므로 NVIDIA 카드가 모두 자면 부르지 않는다.
/// - 연결을 열어 두면 GPU가 잠들지 못할 수 있으므로, 절전을 쓰는 카드(power/control이 auto)는 읽을 때마다 닫는다.
/// DRM에 NVIDIA 카드가 안 보이는 환경(WSL2 등)에서도 NVML이 있을 수 있어서 시도는 한다.
/// </summary>
internal sealed class NvmlGpuReader(string root, INvml nvml)
{
    private readonly Lazy<List<DrmCard>> _cards =
        new(() => DrmCards.Read(root).Where(c => c.VendorId == DrmCards.NvidiaVendor).ToList());

    private readonly Lock _lock = new();

    public bool AllCardsSleeping => _cards.Value.Count > 0 && _cards.Value.All(c => c.IsSleeping);

    /// <summary>측정 스레드와 정적 정보를 처음 읽는 스레드가 동시에 부를 수 있다.</summary>
    public IReadOnlyList<NvmlGpu> Read()
    {
        lock (_lock)
        {
            if (AllCardsSleeping)
                return [];

            var gpus = nvml.Read();
            if (_cards.Value.Any(CanSleep))
                nvml.Close();
            return gpus;
        }
    }

    private static bool CanSleep(DrmCard card) =>
        SysFs.ReadTrimmed(Path.Combine(card.DevicePath, "power", "control")) == "auto";
}

/// <summary>사용자 시스템의 libnvidia-ml.so.1을 부른다. 앱과 함께 배포하지 않는다.</summary>
internal sealed partial class NvmlLibrary : INvml
{
    private const string Library = "libnvidia-ml.so.1";
    private const int Success = 0;
    private const int TemperatureGpu = 0;
    private const int NameBufferSize = 96;

    private bool _open;
    private bool _unsupported;

    public IReadOnlyList<NvmlGpu> Read()
    {
        if (_unsupported)
            return [];
        try
        {
            if (!_open)
            {
                if (Init() != Success)
                    return []; // 드라이버가 나중에 올라올 수 있으니 다음에 다시 시도한다
                _open = true;
            }
            return ReadDevices();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _unsupported = true; // 라이브러리는 실행 중에 생기지 않으니 다시 찾지 않는다
            return [];
        }
    }

    public void Close()
    {
        if (!_open)
            return;
        _open = false;
        _ = Shutdown(); // 닫기에 실패해도 할 수 있는 일이 없다
    }

    private static List<NvmlGpu> ReadDevices()
    {
        var result = new List<NvmlGpu>();
        if (GetCount(out var count) != Success)
            return result;

        var name = new byte[NameBufferSize];
        for (uint i = 0; i < count; i++)
        {
            if (GetHandle(i, out var device) != Success)
                continue;
            // 실패한 호출의 out 값은 믿을 수 없으므로 성공했을 때만 쓴다
            var hasMemory = GetMemory(device, out var memory) == Success;
            result.Add(new NvmlGpu(
                GetName(device, name, NameBufferSize) == Success ? Decode(name) : "NVIDIA GPU",
                GetUtilization(device, out var usage) == Success ? usage.Gpu : null,
                hasMemory ? memory.Used : null,
                hasMemory ? memory.Total : 0,
                GetTemperature(device, TemperatureGpu, out var temperature) == Success ? temperature : null));
        }
        return result;
    }

    private static string Decode(byte[] name)
    {
        var end = Array.IndexOf(name, (byte)0);
        return Encoding.UTF8.GetString(name, 0, end < 0 ? name.Length : end);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [LibraryImport(Library, EntryPoint = "nvmlInit_v2")]
    private static partial int Init();

    [LibraryImport(Library, EntryPoint = "nvmlShutdown")]
    private static partial int Shutdown();

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetCount_v2")]
    private static partial int GetCount(out uint count);

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static partial int GetHandle(uint index, out nint device);

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetName")]
    private static partial int GetName(nint device, [Out] byte[] name, uint length);

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetUtilizationRates")]
    private static partial int GetUtilization(nint device, out Utilization utilization);

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetMemoryInfo")]
    private static partial int GetMemory(nint device, out Memory memory);

    [LibraryImport(Library, EntryPoint = "nvmlDeviceGetTemperature")]
    private static partial int GetTemperature(nint device, int sensor, out uint celsius);
}
