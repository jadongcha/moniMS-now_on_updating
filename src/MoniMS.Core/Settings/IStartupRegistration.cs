namespace MoniMS.Core.Settings;

/// <summary>로그인할 때 앱을 자동으로 실행하는 등록.</summary>
public interface IStartupRegistration
{
    bool IsEnabled { get; }

    /// <param name="executablePath">등록할 실행 파일 경로. 끌 때는 쓰지 않는다.</param>
    void Set(bool enabled, string executablePath);
}
