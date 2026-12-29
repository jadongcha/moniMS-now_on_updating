using MoniMS.App.Services;
using MoniMS.Core.SystemInfo;

namespace MoniMS.App.Tests;

public sealed class DiagnoseCommandTests
{
    private static SystemSnapshot Snapshot(double cpu) =>
        new(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero), cpu, 8UL << 30, 16UL << 30,
            null, null, [new DiskUsage("C:", "OS", 100UL << 30, 75UL << 30)], null, TimeSpan.FromHours(26), [], false);

    [Theory]
    [InlineData(new[] { "--diagnose" }, true)]
    [InlineData(new[] { "--DIAGNOSE" }, true)]
    [InlineData(new[] { "--background", "--diagnose" }, true)]
    [InlineData(new[] { "--background" }, false)]
    [InlineData(new string[0], false)]
    public void Diagnose_is_requested_only_by_its_flag(string[] args, bool expected) =>
        Assert.Equal(expected, DiagnoseCommand.IsRequested(args));

    [Fact]
    public async Task Writes_the_report_from_the_second_snapshot()
    {
        // CPU 사용률은 두 번 읽은 차이로 계산해서 첫 값은 늘 0이다. 그래서 두 번째 값을 출력한다
        var monitor = new FakeSystemMonitor();
        var output = new StringWriter();
        var error = new StringWriter();
        var second = Snapshot(42);

        var run = DiagnoseCommand.RunAsync(monitor, output, error, TimeSpan.FromSeconds(5));
        monitor.Raise(Snapshot(11));
        monitor.Raise(second);

        Assert.Equal(0, await run);
        Assert.Equal(DiagnosticReport.Build(monitor.StaticInfo, second), output.ToString());
        Assert.Empty(error.ToString());
    }

    [Fact]
    public async Task Times_out_with_an_error_and_exit_code_1()
    {
        var monitor = new FakeSystemMonitor();
        var output = new StringWriter();
        var error = new StringWriter();

        var run = DiagnoseCommand.RunAsync(monitor, output, error, TimeSpan.FromMilliseconds(50));
        monitor.Raise(Snapshot(11));

        Assert.Equal(1, await run);
        Assert.Empty(output.ToString());
        Assert.StartsWith("Timed out:", error.ToString());
    }

    [Fact]
    public async Task Timeout_message_names_the_timeout()
    {
        var error = new StringWriter();

        var code = await DiagnoseCommand.RunAsync(new FakeSystemMonitor(), new StringWriter(), error, TimeSpan.FromMilliseconds(1500));

        Assert.Equal(1, code);
        Assert.Contains("within 1.5 seconds", error.ToString());
    }

    [Fact]
    public async Task Read_failure_writes_one_line_and_exit_code_1()
    {
        var monitor = new FakeSystemMonitor { StartThrows = new InvalidOperationException("sensor broke") };
        var output = new StringWriter();
        var error = new StringWriter();

        var code = await DiagnoseCommand.RunAsync(monitor, output, error, TimeSpan.FromSeconds(5));

        Assert.Equal(1, code);
        Assert.Empty(output.ToString());
        Assert.Equal("Diagnose failed: sensor broke" + Environment.NewLine, error.ToString());
    }

    [Fact]
    public void Program_handles_diagnose_before_starting_the_app()
    {
        // 진단은 실행 중인 MoniMS를 넘겨받거나 설정 창을 띄우지 않아야 한다:
        // Velopack 처리 뒤, Avalonia(단일 실행 확인 포함)를 시작하기 전에 끝난다.
        var source = File.ReadAllText(Path.Combine(NoLiteralTextTests.RepoRoot(), "src", "MoniMS.App", "Program.cs"));
        var velopack = source.IndexOf(".Run();", StringComparison.Ordinal);
        var diagnose = source.IndexOf("DiagnoseCommand.IsRequested", StringComparison.Ordinal);
        var avalonia = source.IndexOf("BuildAvaloniaApp().StartWithClassicDesktopLifetime", StringComparison.Ordinal);

        Assert.True(velopack >= 0 && diagnose > velopack && avalonia > diagnose,
            $"Velopack {velopack}, diagnose {diagnose}, Avalonia {avalonia}");
    }
}
