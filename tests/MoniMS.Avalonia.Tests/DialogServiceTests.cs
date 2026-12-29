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
    public void Error_owner_is_only_a_visible_manager_window()
    {
        // 위젯 창은 바탕화면 맨 아래에 있어서 오류 창의 소유 창이 되면 오류 창이 그 아래로 가라앉는다
        var widget = new Window();
        var manager = new ManagerWindow();
        widget.Show();
        try
        {
            widget.Activate();
            Assert.Null(DialogService.PickErrorOwner([widget, manager])); // 설정 창이 닫혀 있다
            manager.Show();
            Assert.Same(manager, DialogService.PickErrorOwner([widget, manager]));
            manager.WindowState = WindowState.Minimized;
            Assert.Null(DialogService.PickErrorOwner([widget, manager])); // 최소화된 창이 가지면 오류 창도 숨는다
        }
        finally
        {
            widget.Close();
            manager.Close();
        }
    }

    [AvaloniaFact]
    public async Task Ownerless_dialog_shows_in_the_taskbar_centred_on_screen()
    {
        // 소유 창이 없으면 다른 창 뒤에 가려져도 작업 표시줄에서 찾을 수 있어야 한다
        var dialog = new ConfirmDialog("m", false, okOnly: true);
        Assert.False(dialog.ShowInTaskbar);
        var task = DialogService.ShowAsync<bool>(dialog, null, () => dialog.Result);
        Assert.True(dialog.ShowInTaskbar);
        Assert.Equal(WindowStartupLocation.CenterScreen, dialog.WindowStartupLocation);
        dialog.YesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await task;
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
