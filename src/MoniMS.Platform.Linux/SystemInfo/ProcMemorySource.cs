using System.Globalization;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>/proc/meminfo. MemAvailable이 없는 옛 커널은 MemFree를 쓴다.</summary>
internal sealed class ProcMemorySource(string root) : IMemoryInfoSource
{
    private const ulong BytesPerKb = 1024;

    private readonly string _path = Path.Combine(root, "proc", "meminfo");

    public MemoryInfo Read()
    {
        if (SysFs.ReadText(_path) is not { } text)
            return default;

        ulong? total = null, available = null, free = null;
        foreach (var line in text.Split('\n'))
        {
            var fields = line.Split([' ', ':'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || !ulong.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kb))
                continue;
            switch (fields[0])
            {
                case "MemTotal":
                    total = kb * BytesPerKb;
                    break;
                case "MemAvailable":
                    available = kb * BytesPerKb;
                    break;
                case "MemFree":
                    free = kb * BytesPerKb;
                    break;
            }
        }
        return new MemoryInfo(total ?? 0, available ?? free ?? 0);
    }
}
