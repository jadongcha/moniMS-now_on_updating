using Microsoft.Extensions.DependencyInjection;
using MoniMS.Core.SystemInfo;
using MoniMS.Platform.Linux;

// 리눅스에서 시스템 정보를 실제로 읽어 출력한다. WPF 앱은 리눅스에서 실행되지 않아서 따로 만든 콘솔 프로그램이다.
// 앱이 리눅스에서 돌아가게 되면(Phase 3) MoniMS --diagnose로 옮길 수 있다.
if (!OperatingSystem.IsLinux())
{
    Console.Error.WriteLine("MoniMS.Diagnose reads Linux system info, so it only runs on Linux.");
    return 1;
}

using var services = new ServiceCollection()
    .AddLinuxPlatform()
    .AddSingleton<SystemMonitor>()
    .BuildServiceProvider();
var monitor = services.GetRequiredService<SystemMonitor>();

// CPU 사용률은 두 번 읽은 차이로 계산해서 첫 값은 항상 0이다. 그래서 두 번째 값을 출력한다
var second = new TaskCompletionSource<SystemSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
var snapshots = 0;
monitor.SnapshotUpdated += (_, snapshot) =>
{
    if (++snapshots == 2)
        second.TrySetResult(snapshot);
};
monitor.Start();

try
{
    var snapshot = await second.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Console.Write(DiagnosticReport.Build(monitor.StaticInfo, snapshot));
    return 0;
}
catch (TimeoutException)
{
    Console.Error.WriteLine("Timed out: system info could not be read within 5 seconds.");
    return 1;
}
