namespace MoniMS.Platform.Linux.Tests;

/// <summary>임시 폴더에 만드는 가짜 리눅스 루트 (/proc, /sys, /etc).</summary>
internal sealed class FakeRoot : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "MoniMS.LinuxTests", Guid.NewGuid().ToString("N"));

    public FakeRoot() => Directory.CreateDirectory(Root);

    public FakeRoot Write(string relativePath, string content)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return this;
    }

    public void Delete(string relativePath) => File.Delete(Path.Combine(Root, relativePath));

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
