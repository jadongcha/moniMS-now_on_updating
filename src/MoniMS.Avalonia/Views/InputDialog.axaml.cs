using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MoniMS.Avalonia.Views;

public partial class InputDialog : Window
{
    public InputDialog()
    {
        InitializeComponent();
    }

    public InputDialog(string title, string prompt, string initial) : this()
    {
        Title = title;
        PromptText.Text = prompt;
        Input.Text = initial;
        Opened += (_, _) =>
        {
            Input.Focus();
            Input.SelectAll();
        };
    }

    /// <summary>확인하면 입력한 글자, 닫거나 취소하면 null.</summary>
    private void OnOk(object? sender, RoutedEventArgs e) => Close(Input.Text ?? "");

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
