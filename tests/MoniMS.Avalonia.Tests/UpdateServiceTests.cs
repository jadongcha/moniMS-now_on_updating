using Microsoft.Extensions.Logging;
using MoniMS.Avalonia.Services;
using Velopack;

namespace MoniMS.Avalonia.Tests;

/// <summary>업데이트 재시작. 실제 Velopack 재시작은 부르지 않고 가짜로 바꾼다.</summary>
public sealed class UpdateServiceTests
{
    private static UpdateInfo Update() => new(new VelopackAsset { Version = SemanticVersion.Parse("9.9.9") }, false, null, []);

    [Fact]
    public void Runs_the_before_restart_step_first()
    {
        // Velopack이 프로세스를 바로 끝내서 Avalonia Exit이 오지 않는다 → 트레이 아이콘을 먼저 지워야 한다
        var steps = new List<string>();
        var updates = new UpdateService(new ListLogger<UpdateService>(), beforeRestart: () => steps.Add("tray"))
        {
            Restart = _ => steps.Add("restart"),
        };

        updates.ApplyAndRestart(Update());

        Assert.Equal(["tray", "restart"], steps);
    }

    [Fact]
    public void Restarts_even_when_the_before_restart_step_fails()
    {
        var restarted = false;
        var logger = new ListLogger<UpdateService>();
        var updates = new UpdateService(logger, beforeRestart: () => throw new InvalidOperationException("tray"))
        {
            Restart = _ => restarted = true,
        };

        updates.ApplyAndRestart(Update());

        Assert.True(restarted);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
    }
}
