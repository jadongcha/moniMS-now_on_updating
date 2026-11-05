using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Windows.SystemInfo;

/// <summary>고정 드라이브(C:, D: ...) 목록.</summary>
internal sealed class WindowsDiskSource : IDiskSource
{
    public IReadOnlyList<DiskUsage> Read()
    {
        var result = new List<DiskUsage>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    result.Add(new DiskUsage(d.Name.TrimEnd('\\'), d.VolumeLabel, (ulong)d.TotalSize, (ulong)d.TotalFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 읽을 수 없는 드라이브는 건너뛴다
            }
        }
        return result;
    }
}
