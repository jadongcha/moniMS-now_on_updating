namespace MoniMS.Core.Files;

/// <summary>파일 관리자 보기 설정.</summary>
public readonly record struct FileViewSettings(bool ShowHidden, bool ShowProtected, bool ConfirmRecycle);

/// <summary>파일 위젯의 OS 동작. 실패는 예외로, 사용자가 취소하면 OperationCanceledException.</summary>
public interface IFileShell
{
    FileViewSettings GetViewSettings();

    Task OpenAsync(string path, nint owner);

    Task OpenWithAsync(string path, nint owner);

    /// <summary>폴더를 파일 관리자로 연다.</summary>
    Task OpenFolderAsync(string folder);

    /// <summary>파일 관리자에서 해당 항목을 선택한 채로 보여 준다.</summary>
    Task RevealAsync(string path);

    Task<bool> TransferAsync(IReadOnlyList<string> sources, string targetFolder, TransferAction action, nint owner);

    Task<bool> DeleteAsync(IReadOnlyList<string> paths, bool permanently, nint owner);

    /// <exception cref="IOException">이미 있음, 사용 중 등 (메시지는 번역됨)</exception>
    string Rename(string path, string newName);

    /// <summary>클립보드 호출은 UI 스레드에서만 한다. IOException으로 실패할 수 있다 (다른 프로그램이 잠금).</summary>
    void SetClipboard(IReadOnlyList<string> paths, bool cut);

    (IReadOnlyList<string> Paths, bool Cut) GetClipboard();

    bool ClipboardHasFiles();

    void ClearClipboardIfStill(IReadOnlyList<string> paths);

    void CopyPaths(IEnumerable<string> paths);

    /// <summary>x, y는 화면 픽셀. handleVerb가 true를 돌려주면 OS에 넘기지 않는다.</summary>
    void ShowItemsMenu(nint owner, IReadOnlyList<string> paths, int x, int y, bool extended, Func<string, bool>? handleVerb);

    void ShowFolderMenu(nint owner, string folder, int x, int y, bool extended);

    void ShowProperties(nint owner, IReadOnlyList<string> paths);
}
