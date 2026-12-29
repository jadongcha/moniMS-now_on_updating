using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

public sealed class UiErrorReporterTests
{
    private readonly FakeDialogs _dialogs = new();

    private UiErrorReporter Create() => new(_dialogs, NullLogger<UiErrorReporter>.Instance);

    [AvaloniaFact] // 언어를 바꾸면 살아 있는 창의 바인딩이 다시 그려지므로 UI 스레드에서 바꾼다
    public void Shows_the_message_with_the_wpf_text()
    {
        Localizer.Instance.Apply(AppLanguage.English);
        Create().Report(new InvalidOperationException("boom"));
        Assert.Equal(["Something went wrong:\nboom\n\nSee the log folder for details."], _dialogs.ErrorMessages);
    }

    [Fact]
    public void Only_one_dialog_at_a_time()
    {
        var gate = new TaskCompletionSource();
        _dialogs.ErrorGate = gate;
        var reporter = Create();
        reporter.Report(new InvalidOperationException("a"));
        reporter.Report(new InvalidOperationException("b"));
        reporter.Report(new InvalidOperationException("c"));
        Assert.Single(_dialogs.ErrorMessages);

        gate.SetResult();
        reporter.Report(new InvalidOperationException("d"));
        Assert.Equal(2, _dialogs.ErrorMessages.Count);
    }

    [Fact]
    public void Dialog_failure_is_only_logged()
    {
        _dialogs.ErrorThrows = new InvalidOperationException("no owner");
        var reporter = Create();
        reporter.Report(new InvalidOperationException("a"));
        reporter.Report(new InvalidOperationException("b"));
        Assert.Equal(2, _dialogs.ErrorMessages.Count);
    }
}
