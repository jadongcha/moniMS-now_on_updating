using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using MoniMS.Avalonia.Views;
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

    [AvaloniaFact]
    public async Task Ownerless_confirm_returns_the_clicked_answer()
    {
        var dialog = new ConfirmDialog("q", false);
        var task = DialogService.ShowAsync<bool>(dialog, null, () => dialog.Result);
        dialog.YesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(await task);
    }

    [AvaloniaFact]
    public async Task Ownerless_input_returns_the_text()
    {
        var dialog = new InputDialog("t", "p", "");
        var task = DialogService.ShowAsync<string?>(dialog, null, () => dialog.Result);
        dialog.Input.Text = "abc";
        dialog.FindControl<Button>("OkButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("abc", await task);
    }

    [AvaloniaFact]
    public void OkOnly_dialog_hides_no()
    {
        var dialog = new ConfirmDialog("m", false, okOnly: true);
        Assert.False(dialog.NoButton.IsVisible);
        Assert.True(dialog.YesButton.IsVisible);
    }
}
