using Avalonia.Controls;
using Avalonia.Interactivity;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
    }

    /// <summary>예를 눌렀으면 true. 소유 창 없이 띄워도 읽을 수 있게 속성으로 둔다.</summary>
    public bool Result { get; private set; }

    /// <param name="okOnly">true면 아니요 단추를 숨기고 예 단추 글자를 "OK"로 바꾼다 (오류 안내용).</param>
    public ConfirmDialog(string message, bool warning, bool okOnly = false) : this()
    {
        MessageText.Text = message;
        if (okOnly)
        {
            NoButton.IsVisible = false;
            YesButton.Content = Localizer.Instance["Dialog.Ok"];
        }
        if (warning)
        {
            YesButton.Classes.Remove("primary");
            YesButton.Classes.Add("danger");
        }
    }

    private void OnYes(object? sender, RoutedEventArgs e)
    {
        Result = true;
        Close(true);
    }

    private void OnNo(object? sender, RoutedEventArgs e)
    {
        Result = false;
        Close(false);
    }
}
