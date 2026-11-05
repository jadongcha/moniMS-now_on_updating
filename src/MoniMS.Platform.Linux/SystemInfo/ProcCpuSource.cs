using System.Globalization;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>/proc/stat의 cpu 줄을 이전 값과 비교해 사용률을 계산한다.</summary>
internal sealed class ProcCpuSource(string root) : ICpuUsageSource
{
    /// <summary>user nice system idle iowait irq softirq steal. guest·guest_nice는 user·nice에 이미 포함되어 있어서 뺀다.</summary>
    private const int CountedFields = 8;

    private const int IdleField = 3;
    private const int IowaitField = 4;

    private readonly string _path = Path.Combine(root, "proc", "stat");
    private (long Total, long Idle)? _previous;
    private double _last;

    public void Initialize()
    {
    }

    public double Read()
    {
        if (SysFs.ReadText(_path) is not { } text || Parse(text) is not { } current)
            return _last;

        if (_previous is { } previous)
        {
            var total = current.Total - previous.Total;
            var idle = current.Idle - previous.Idle;
            if (total < 0 || idle < 0)
                _last = 0;
            else if (total > 0) // 차이가 0이면 그사이 시간이 흐르지 않은 것이라 이전 값을 유지한다
                _last = Math.Clamp((total - idle) * 100.0 / total, 0, 100);
        }
        _previous = current;
        return _last;
    }

    private static (long Total, long Idle)? Parse(string text)
    {
        var end = text.IndexOf('\n', StringComparison.Ordinal);
        var line = end < 0 ? text : text[..end];
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length <= IdleField + 1 || fields[0] != "cpu")
            return null;

        long total = 0, idle = 0;
        for (var i = 0; i < CountedFields && i + 1 < fields.Length; i++)
        {
            if (!long.TryParse(fields[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                return null;
            total += value;
            if (i is IdleField or IowaitField)
                idle += value;
        }
        return (total, idle);
    }
}
