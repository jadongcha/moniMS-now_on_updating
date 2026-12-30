using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.App.Services;
using MoniMS.Core.Localization;

namespace MoniMS.App.Tests;

public sealed class UpdateCheckerTests
{
    private readonly FakeNotifier _notifier = new();
    private readonly List<TimeSpan> _waited = [];

    public UpdateCheckerTests() => TestLanguage.Apply(AppLanguage.English);

    /// <summary>기다린 시간만 기록하고 바로 끝나는 가짜 지연.</summary>
    private Task Delay(TimeSpan time, CancellationToken cancellation)
    {
        _waited.Add(time);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Waits_15s_2m_10m_30m_between_failures()
    {
        var calls = 0;
        var checker = new UpdateChecker(_ => { calls++; throw new InvalidOperationException("offline"); },
            _notifier, NullLogger<UpdateChecker>.Instance, Delay);

        await checker.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal([TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30)], _waited);
        Assert.Equal(4, calls);
        Assert.Empty(_notifier.Sent);
    }

    [Fact]
    public async Task Stops_after_the_first_answer()
    {
        var calls = 0;
        var checker = new UpdateChecker(_ => { calls++; return Task.FromResult<string?>(null); },
            _notifier, NullLogger<UpdateChecker>.Instance, Delay);

        await checker.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, calls);
        Assert.Empty(_notifier.Sent);
    }

    [Fact]
    public async Task Failed_notification_does_not_check_again()
    {
        // 알림을 못 띄운 것은 확인 실패가 아니다: 다시 확인하면 알림이 두 번 갈 수 있다
        var calls = 0;
        var checker = new UpdateChecker(_ => { calls++; return Task.FromResult<string?>("1.2.3"); },
            new ThrowingNotifier(), NullLogger<UpdateChecker>.Instance, Delay);

        await checker.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, calls);
        Assert.Equal([TimeSpan.FromSeconds(15)], _waited);
    }

    private sealed class ThrowingNotifier : INotifier
    {
        public void Notify(string title, string message, bool warning = false) =>
            throw new InvalidOperationException("tray is gone");
    }

    [Fact]
    public async Task Notifies_once_when_an_update_is_found()
    {
        var calls = 0;
        var checker = new UpdateChecker(_ =>
        {
            calls++;
            return calls == 1 ? throw new InvalidOperationException("offline") : Task.FromResult<string?>("1.2.3");
        }, _notifier, NullLogger<UpdateChecker>.Instance, Delay);

        await checker.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, calls);
        var sent = Assert.Single(_notifier.Sent);
        Assert.Equal(("Update available", "MoniMS 1.2.3 is ready. Open Settings → General to update.", false), sent);
    }

    [Fact]
    public async Task Stops_quietly_when_cancelled()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        var logger = new ListLogger<UpdateChecker>();
        var checker = new UpdateChecker(_ => { calls++; return Task.FromResult<string?>("9.9.9"); }, _notifier, logger,
            (_, token) =>
            {
                cts.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            });

        await checker.RunAsync(cts.Token);

        Assert.Equal(0, calls);
        Assert.Empty(_notifier.Sent);
        Assert.Equal(0, logger.Warnings);
    }

    [Fact]
    public async Task Does_not_notify_when_cancelled_during_the_check()
    {
        // 확인을 기다리는 중 앱이 끝나기 시작했으면 새 버전을 찾았어도 알림을 띄우지 않는다
        using var cts = new CancellationTokenSource();
        var logger = new ListLogger<UpdateChecker>();
        var checker = new UpdateChecker(_ =>
        {
            cts.Cancel();
            return Task.FromResult<string?>("9.9.9");
        }, _notifier, logger, Delay);

        await checker.RunAsync(cts.Token);

        Assert.Empty(_notifier.Sent);
        Assert.Equal(0, logger.Warnings);
    }
}
