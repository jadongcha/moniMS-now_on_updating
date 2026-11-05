using System.Runtime.InteropServices;
using MoniMS.Platform.Windows.Interop;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Platform.Windows.SystemInfo;

/// <summary>GlobalMemoryStatusEx로 물리 메모리를 읽는다. 실패하면 0.</summary>
internal sealed class WindowsMemoryInfoSource : IMemoryInfoSource
{
    public MemoryInfo Read()
    {
        var status = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        return NativeMethods.GlobalMemoryStatusEx(ref status)
            ? new MemoryInfo(status.ullTotalPhys, status.ullAvailPhys)
            : default;
    }
}
