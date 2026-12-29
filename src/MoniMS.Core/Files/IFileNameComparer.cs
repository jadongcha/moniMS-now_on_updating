namespace MoniMS.Core.Files;

/// <summary>파일 위젯의 이름 비교. OS의 파일 관리자와 같은 순서가 되도록 OS별로 구현한다.</summary>
public interface IFileNameComparer
{
    /// <returns>a가 앞이면 음수, 같다고 보면 0, 뒤면 양수.</returns>
    int Compare(string a, string b);
}
