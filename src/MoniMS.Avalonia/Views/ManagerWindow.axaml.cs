using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using MoniMS.Avalonia.ViewModels;

namespace MoniMS.Avalonia.Views;

public partial class ManagerWindow : Window
{
    public ManagerWindow()
    {
        InitializeComponent();
    }

    /// <summary>창이 닫히면 view model의 전역 구독(언어, 위젯, 미디어)을 푼다.</summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        (DataContext as ManagerViewModel)?.Detach();
    }

    /// <summary>프리셋을 두 번 누르면 적용한다. 목록의 빈 곳이나 스크롤바를 두 번 누른 것은 무시한다.</summary>
    private void OnPresetDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is null)
            return;
        if (DataContext is ManagerViewModel vm && vm.ApplyCommand.CanExecute(null))
            vm.ApplyCommand.Execute(null);
    }

    /// <summary>
    /// 모든 모니터를 합친 화면 너비 (DIP, 사진 위젯 크기 슬라이더 최댓값). 화면 정보가 없으면 <paramref name="fallback"/>.
    /// </summary>
    public static double VirtualScreenWidth(Screens? screens, double fallback = 1920)
    {
        var all = screens?.All;
        if (all is null || all.Count == 0)
            return fallback;
        var left = all.Min(s => s.Bounds.X / s.Scaling);
        var right = all.Max(s => (s.Bounds.X + s.Bounds.Width) / s.Scaling);
        return right > left ? right - left : fallback;
    }
}
