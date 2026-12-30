using MoniMS.Platform.Linux.Desktop;

namespace MoniMS.Platform.Linux.Tests;

/// <summary>X11 호출을 원자 이름으로 기록하는 가짜. 쌓임 목록·창 상태·사각형을 미리 넣을 수 있다.</summary>
internal sealed class FakeX11Display : IX11Display
{
    private readonly Dictionary<string, nint> _atoms = [];

    public List<string> Calls { get; } = [];

    /// <summary>루트 창 목록 속성 (이름 → 창 번호들, 아래에서 위 순서).</summary>
    public Dictionary<string, List<nint>> RootLists { get; } = [];

    /// <summary>창별 원자 목록 속성 ((창, 속성 이름) → 원자 이름들).</summary>
    public Dictionary<(nint Window, string Property), List<string>> WindowAtoms { get; } = [];

    /// <summary>보이는 창의 루트 좌표 사각형. 없으면 보이지 않는 창.</summary>
    public Dictionary<nint, X11Rect> Frames { get; } = [];

    public bool Disposed { get; private set; }

    public nint InternAtom(string name)
    {
        if (!_atoms.TryGetValue(name, out var atom))
            _atoms[name] = atom = _atoms.Count + 1;
        return atom;
    }

    public string NameOf(nint atom) => _atoms.First(a => a.Value == atom).Key;

    private string Names(IEnumerable<nint> atoms) => string.Join(",", atoms.Select(NameOf));

    public void AppendAtoms(nint window, nint property, IReadOnlyList<nint> atoms) =>
        Calls.Add($"append {window} {NameOf(property)} {Names(atoms)}");

    public void SendNetWmState(nint window, bool add, nint first, nint second) =>
        Calls.Add($"state {window} {(add ? "add" : "remove")} {Names([first, second])}");

    public void SetInputShapeEmpty(nint window) => Calls.Add($"shape-empty {window}");

    public void ResetInputShape(nint window) => Calls.Add($"shape-reset {window}");

    public IReadOnlyList<nint> GetRootWindowList(nint property)
    {
        Calls.Add($"list {NameOf(property)}");
        return RootLists.TryGetValue(NameOf(property), out var list) ? list : [];
    }

    public IReadOnlyList<nint> GetAtoms(nint window, nint property) =>
        WindowAtoms.TryGetValue((window, NameOf(property)), out var names) ? [.. names.Select(InternAtom)] : [];

    public X11Rect? GetFrameRect(nint window) => Frames.TryGetValue(window, out var rect) ? rect : null;

    public void Flush() => Calls.Add("flush");

    public void Dispose() => Disposed = true;
}
