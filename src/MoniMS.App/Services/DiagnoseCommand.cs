using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.SystemInfo;
#if WINDOWS
using MoniMS.Platform.Windows;
#else
using MoniMS.Platform.Linux;
#endif

namespace MoniMS.App.Services;

/// <summary>
/// <c>MoniMS --diagnose</c>: 이 OS에서 MoniMS가 읽는 시스템 정보를 콘솔에 출력하고 끝낸다.
/// 앱 창, 단일 실행 잠금, 로그 파일은 건드리지 않으므로 MoniMS가 실행 중이어도 그대로 둔다.
/// 출력은 진단용이라 영어로 고정한다 (리소스 아님).
/// </summary>
public static class DiagnoseCommand
{
    private const string Flag = "--diagnose";

    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase));

    /// <summary>앱의 OS별 구현으로 값을 읽어 출력한다. 종료 코드를 돌려준다.</summary>
    public static int Run()
    {
#if WINDOWS
        // 창 앱이라 표준 출력이 없을 수 있다. 출력할 곳이 없으면(탐색기에서 실행) 조용히 끝낸다
        if (!WindowsConsole.PrepareOutput())
            return 0;
#endif
        using var services = new ServiceCollection()
            .AddLogging() // 공급자가 없어서 로그 파일을 만들지 않는다
#if WINDOWS
            .AddWindowsPlatform()
#else
            .AddLinuxPlatform()
#endif
            .AddSingleton<ISystemMonitor, SystemMonitor>()
            .BuildServiceProvider();
        var monitor = services.GetRequiredService<ISystemMonitor>();
        var code = RunAsync(monitor, Console.Out, Console.Error, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        Console.Out.Flush();
        return code;
    }

    /// <summary>
    /// 두 번째 스냅샷으로 보고서를 쓴다. CPU 사용률은 두 번 읽은 차이로 계산해서 첫 값은 늘 0이기 때문이다.
    /// 시간 안에 두 번째 값이 오지 않거나 값을 읽다 실패하면 오류를 한 줄 쓰고 1을 돌려준다.
    /// </summary>
    public static async Task<int> RunAsync(ISystemMonitor monitor, TextWriter output, TextWriter error, TimeSpan timeout)
    {
        var second = new TaskCompletionSource<SystemSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var snapshots = 0;
        void OnSnapshot(object? sender, SystemSnapshot snapshot)
        {
            if (Interlocked.Increment(ref snapshots) == 2)
                second.TrySetResult(snapshot);
        }

        monitor.SnapshotUpdated += OnSnapshot;
        try
        {
            monitor.Start();
            var snapshot = await second.Task.WaitAsync(timeout).ConfigureAwait(false);
            await output.WriteAsync(DiagnosticReport.Build(monitor.StaticInfo, snapshot)).ConfigureAwait(false);
            return 0;
        }
        catch (TimeoutException)
        {
            var seconds = timeout.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
            await error.WriteLineAsync($"Timed out: system info could not be read within {seconds} seconds.").ConfigureAwait(false);
            return 1;
        }
        catch (Exception ex)
        {
            // 진단 도구라 스택 추적 대신 한 줄로 알린다 (자세한 원인이 필요하면 앱 로그를 본다)
            await error.WriteLineAsync($"Diagnose failed: {ex.Message}").ConfigureAwait(false);
            return 1;
        }
        finally
        {
            monitor.SnapshotUpdated -= OnSnapshot;
            monitor.Stop();
        }
    }
}
