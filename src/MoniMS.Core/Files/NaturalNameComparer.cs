namespace MoniMS.Core.Files;

/// <summary>
/// 숫자는 크기대로(file2 &lt; file10), 나머지는 대소문자 없이 비교한다. OS 함수 없이 어디서나 같게 동작한다.
/// Windows는 파일 탐색기와 순서를 맞추려고 이것 대신 StrCmpLogicalW를 쓴다.
/// </summary>
public sealed class NaturalNameComparer : IFileNameComparer
{
    public static NaturalNameComparer Instance { get; } = new();

    public int Compare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                var x = DigitRun(a, ref i);
                var y = DigitRun(b, ref j);
                // 정수로 바꾸지 않아서 숫자가 아무리 길어도 넘치지 않는다: 앞의 0을 뗀 뒤 긴 쪽이 크다
                var r = x.Length != y.Length ? x.Length - y.Length : x.SequenceCompareTo(y);
                if (r != 0)
                    return r;
                continue;
            }
            var c = char.ToUpperInvariant(a[i++]).CompareTo(char.ToUpperInvariant(b[j++]));
            if (c != 0)
                return c;
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    /// <summary>i부터 이어지는 숫자를 앞의 0을 떼고 돌려주고, i를 그 뒤로 옮긴다.</summary>
    private static ReadOnlySpan<char> DigitRun(string s, ref int i)
    {
        var start = i;
        while (i < s.Length && char.IsAsciiDigit(s[i]))
            i++;
        return s.AsSpan(start, i - start).TrimStart('0');
    }
}
