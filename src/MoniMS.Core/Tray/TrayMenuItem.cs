namespace MoniMS.Core.Tray;

/// <summary>
/// 트레이 메뉴 항목 하나. OS별 트레이 구현이 이것을 실제 메뉴로 바꾼다.
/// </summary>
/// <param name="Text">보이는 글자 (그대로 보인다. '&amp;'를 밑줄 표시로 바꾸는 일은 구현이 막는다)</param>
/// <param name="Click">눌렀을 때 동작. 없으면 눌러도 아무 일도 없다 (머리글 등)</param>
/// <param name="IsChecked">체크 표시</param>
/// <param name="IsEnabled">false면 흐리게 보이고 누를 수 없다</param>
/// <param name="IsBold">굵게 (머리글)</param>
/// <param name="Children">하위 메뉴 항목. 있으면 이 항목은 하위 메뉴를 연다</param>
public sealed record TrayMenuItem(string Text, Action? Click = null, bool IsChecked = false, bool IsEnabled = true,
    bool IsBold = false, IReadOnlyList<TrayMenuItem>? Children = null)
{
    /// <summary>구분선이면 true. 나머지 속성은 쓰지 않는다.</summary>
    public bool IsSeparator { get; init; }

    /// <summary>구분선 항목.</summary>
    public static TrayMenuItem Separator { get; } = new("") { IsSeparator = true };
}
