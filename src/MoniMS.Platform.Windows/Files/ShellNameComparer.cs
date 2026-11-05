using MoniMS.Core.Files;
using MoniMS.Platform.Windows.Interop;

namespace MoniMS.Platform.Windows.Files;

/// <summary>파일 탐색기 순서 (StrCmpLogicalW).</summary>
internal sealed class ShellNameComparer : IFileNameComparer
{
    public int Compare(string a, string b) => NativeMethods.StrCmpLogicalW(a, b);
}
