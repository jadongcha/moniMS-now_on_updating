namespace MoniMS.App.Tests;

public sealed class AppStopTests
{
    [Fact]
    public void Stop_can_run_twice()
    {
        // 리눅스에서는 설정 창 닫기와 종료가 겹쳐 Exit가 두 번 올 수 있다. 두 번째는 아무것도 하지 않아야 한다
        var app = new App();
        var stopping = new CancellationTokenSource();

        app.Stop(stopping);
        var second = Record.Exception(() => app.Stop(stopping));

        Assert.Null(second);
    }
}
