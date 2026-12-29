using System.Text;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Linux.SystemInfo;

/// <summary>
/// /proc/self/mounts에서 사용자가 쓰는 로컬 디스크만 골라낸다.
/// 어떤 디스크를 보여 줄지 분명히 하려고 DriveInfo.DriveType 대신 파일시스템 형식을 직접 본다.
/// </summary>
internal sealed class LinuxDiskSource(string root, Func<string, (ulong Total, ulong Free)?>? capacity = null) : IDiskSource
{
    /// <summary>모르는 형식은 가상 파일시스템일 가능성이 커서 허용 목록으로 고른다.</summary>
    private static readonly HashSet<string> LocalFileSystems = new(StringComparer.Ordinal)
    {
        "ext2", "ext3", "ext4", "btrfs", "xfs", "zfs", "f2fs", "ntfs", "ntfs3", "fuseblk", "vfat", "exfat", "bcachefs", "jfs",
    };

    private readonly string _path = Path.Combine(root, "proc", "self", "mounts");
    private readonly Func<string, (ulong Total, ulong Free)?> _capacity = capacity ?? ReadCapacity;

    public IReadOnlyList<DiskUsage> Read()
    {
        if (SysFs.ReadText(_path) is not { } text)
            return [];

        // btrfs 서브볼륨이나 바인드 마운트는 같은 장치라 용량이 같으므로 가장 짧은 경로 하나만 남긴다
        var shortest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3)
                continue;
            var device = Unescape(fields[0]);
            var mountPoint = Unescape(fields[1]);
            if (!IsUserDisk(device, mountPoint, fields[2]))
                continue;
            if (!shortest.TryGetValue(device, out var known) || mountPoint.Length < known.Length)
                shortest[device] = mountPoint;
        }

        var result = new List<DiskUsage>();
        foreach (var mountPoint in shortest.Values.Order(StringComparer.Ordinal))
        {
            if (_capacity(mountPoint) is { Total: > 0 } size)
                result.Add(new DiskUsage(mountPoint, "", size.Total, size.Free)); // 라벨은 리눅스 VolumeLabel이 경로와 같아서 비워 둔다
        }
        return result;
    }

    private static bool IsUserDisk(string device, string mountPoint, string fileSystem) =>
        LocalFileSystems.Contains(fileSystem)
        && !device.StartsWith("/dev/loop", StringComparison.Ordinal)
        && mountPoint is not ("/boot" or "/efi")
        && !mountPoint.StartsWith("/boot/", StringComparison.Ordinal);

    /// <summary>mounts 파일은 공백과 역슬래시를 8진수로 적는다 ("\040" → 공백).</summary>
    private static string Unescape(string value)
    {
        if (!value.Contains('\\', StringComparison.Ordinal))
            return value;

        var result = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 3 < value.Length && IsOctal(value[i + 1]) && IsOctal(value[i + 2]) && IsOctal(value[i + 3]))
            {
                result.Append((char)(((value[i + 1] - '0') * 64) + ((value[i + 2] - '0') * 8) + (value[i + 3] - '0')));
                i += 3;
            }
            else
            {
                result.Append(value[i]);
            }
        }
        return result.ToString();
    }

    private static bool IsOctal(char c) => c is >= '0' and <= '7';

    private static (ulong Total, ulong Free)? ReadCapacity(string mountPoint)
    {
        try
        {
            var drive = new DriveInfo(mountPoint);
            return ((ulong)drive.TotalSize, (ulong)drive.TotalFreeSpace);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // 권한이 없거나 사라진 마운트는 건너뛴다
        }
    }
}
