using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MoniMS.Avalonia.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
    }

    public ConfirmDialog(string message, bool warning) : this()
    {
        MessageText.Text = message;
        if (warning)
        {
            YesButton.Classes.Remove("primary");
            YesButton.Classes.Add("danger");
        }
    }

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);

    private void OnNo(object? sender, RoutedEventArgs e) => Close(false);
}
