using System.Reflection;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// GitHub Releases를 통한 자동 업데이트 (Velopack).
/// 설치 프로그램으로 설치된 경우에만 동작하고, 개발 중 실행(dotnet run 등)에서는 꺼져 있다.
/// </summary>
public sealed class UpdateService
{
    private readonly ILogger<UpdateService> _logger;
    private readonly UpdateManager? _manager;
    private readonly Action? _beforeRestart;

    /// <param name="beforeRestart">
    /// 재시작 직전에 부르는 정리 (앱에서는 트레이 아이콘 지우기). Velopack이 프로세스를 바로 끝내서
    /// Avalonia의 Exit 처리가 돌지 않으므로 여기서 먼저 한다 (WPF ManagerViewModel이 트레이를 먼저 지운 것과 같음).
    /// </param>
    public UpdateService(ILogger<UpdateService> logger, Action? beforeRestart = null)
    {
        _logger = logger;
        _beforeRestart = beforeRestart;
        Restart = update => _manager!.ApplyUpdatesAndRestart(update.TargetFullRelease);
        RepositoryUrl = typeof(UpdateService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value;

        // 저장소 주소가 아직 기본값(OWNER)이면 업데이트 확인 안 함
        if (RepositoryUrl is { Length: > 0 } && !RepositoryUrl.Contains("/OWNER/", StringComparison.Ordinal))
        {
            try
            {
                _manager = new UpdateManager(new GithubSource(RepositoryUrl, null, false));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Update manager could not be created");
            }
        }
    }

    public string? RepositoryUrl { get; }

    /// <summary>설치 프로그램으로 설치돼서 업데이트가 가능한지.</summary>
    public bool IsSupported => _manager?.IsInstalled == true;

    public string CurrentVersion =>
        _manager?.CurrentVersion?.ToString()
        ?? typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "dev";

    /// <summary>새 버전이 있으면 반환, 없으면 null.</summary>
    public async Task<UpdateInfo?> CheckAsync()
    {
        if (!IsSupported)
            return null;
        return await _manager!.CheckForUpdatesAsync().ConfigureAwait(false);
    }

    public Task DownloadAsync(UpdateInfo update, Action<int>? progress = null) =>
        _manager!.DownloadUpdatesAsync(update, progress);

    /// <summary>실제 재시작 (Velopack). 테스트에서 가짜로 바꾼다.</summary>
    internal Action<UpdateInfo> Restart { get; init; }

    /// <summary>재시작 전 정리를 한 뒤 앱을 즉시 종료하고 업데이트를 적용해 다시 실행한다.</summary>
    public void ApplyAndRestart(UpdateInfo update)
    {
        RunBeforeRestart();
        Restart(update);
    }

    /// <summary>재시작 전 정리. 실패해도 업데이트는 끝까지 하도록 로그만 남긴다 (테스트용 internal).</summary>
    internal void RunBeforeRestart()
    {
        try
        {
            _beforeRestart?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cleaning up before the update restart failed");
        }
    }
}
