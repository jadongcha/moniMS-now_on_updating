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

    /// <summary>확인하면 입력한 글자, 닫거나 취소하면 null. 소유 창 없이 띄워도 읽을 수 있게 속성으로 둔다.</summary>
    public string? Result { get; private set; }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        Result = Input.Text ?? "";
        Close(Result);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Result = null;
        Close(null);
    }
}
