using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using MoniMS.Avalonia.Services;

namespace MoniMS.Avalonia.Tests;

public sealed class DialogServiceTests
{
    [AvaloniaFact]
    public void PickOwner_skips_hidden_windows()
    {
        var hidden = new Window();
        var shown = new Window();
        shown.Show();
        var hiddenMain = new Window();
        try
        {
            Assert.Same(shown, DialogService.PickOwner([hidden, shown], null));
            Assert.Same(shown, DialogService.PickOwner([hidden, shown], hiddenMain));
            Assert.Null(DialogService.PickOwner([hidden], hiddenMain));
            Assert.Null(DialogService.PickOwner([], null));
        }
        finally
        {
            shown.Close();
        }
    }

    [AvaloniaFact]
    public void PickOwner_prefers_a_visible_main_window_over_other_windows()
    {
        var other = new Window();
        var main = new Window();
        other.Show();
        main.Show();
        try
        {
            Assert.Same(main, DialogService.PickOwner([other, main], main));
        }
        finally
        {
            other.Close();
            main.Close();
        }
    }
}
