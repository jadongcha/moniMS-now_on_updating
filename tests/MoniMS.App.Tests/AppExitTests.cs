using MoniMS.App.Services;

namespace MoniMS.App.Tests;

public class AppExitTests
{
    [Fact]
    public void Request_raises_once()
    {
        var exit = new AppExit();
        var raised = 0;
        exit.Requested += (_, _) => raised++;

        Assert.False(exit.IsRequested);
        exit.Request();
        exit.Request();

        Assert.Equal(1, raised);
        Assert.True(exit.IsRequested);
    }
}
