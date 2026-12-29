using MoniMS.Core.Desktop;

namespace MoniMS.Core.Files;

/// <summary>아이콘 하나를 가리키는 요청. Key가 같으면 같은 아이콘이라 캐시에 쓴다.</summary>
/// <param name="PerFile">파일마다 아이콘이 다른지 (exe, 바로 가기 등).</param>
/// <param name="Native">구현만 아는 값 (Windows: 파일 속성).</param>
public sealed record FileIconRequest(string Key, string Path, bool PerFile, int Native);

public interface IFileIconSource : IDisposable
{
    FileIconRequest CreateRequest(string path, bool isFolder, FileAttributes attributes);

    /// <summary>전용 스레드에서 읽는다. 실패하거나 끝나는 중이면 null.</summary>
    Task<DecodedPixels?> LoadAsync(FileIconRequest request);

    Task<string> GetDisplayNameAsync(string path);
}
