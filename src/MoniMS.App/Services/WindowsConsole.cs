#if WINDOWS
using System.Runtime.InteropServices;

namespace MoniMS.App.Services;

/// <summary>
/// 창 앱(WinExe)은 콘솔이 없어서 <c>Console.Out</c>에 써도 아무 데도 나오지 않는다.
/// 진단 출력을 위해 실행한 명령창에 붙는다.
/// </summary>
internal static class WindowsConsole
{
    private const int StdOutputHandle = -11;
    private const int AttachParentProcess = -1;

    /// <summary>
    /// 출력할 곳이 있으면 true. 출력을 파이프·파일로 넘겼으면 그 핸들을 그대로 쓰고,
    /// 아니면 부모 프로세스의 콘솔에 붙는다. .NET은 표준 핸들을 처음 쓸 때 읽으므로 Console을 쓰기 전에 불러야 한다.
    /// </summary>
    public static bool PrepareOutput()
    {
        var handle = GetStdHandle(StdOutputHandle);
        if (handle != IntPtr.Zero && handle != new IntPtr(-1))
            return true;
        return AttachConsole(AttachParentProcess);
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int dwProcessId);
}
#endif
