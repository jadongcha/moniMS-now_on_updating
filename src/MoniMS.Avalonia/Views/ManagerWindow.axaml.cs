using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Presets;

namespace MoniMS.Avalonia.Views;

public partial class ManagerWindow : Window
{
    public ManagerWindow()
    {
        InitializeComponent();
        // XAML의 806 x 564는 Windows용이다. WPF의 820 x 600은 제목 표시줄과 테두리를 포함한 바깥 크기인데
        // Avalonia의 Width/Height는 안쪽 영역 크기라서, 175% 배율에서 잰 장식 크기(가로 14, 세로 36)를 뺐다.
        // 그 밖의 OS는 창 장식 크기를 알 수 없으므로 안쪽 영역을 820 x 600 그대로 둔다.
        if (!OperatingSystem.IsWindows())
        {
            Width = 820;
            Height = 600;
        }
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

    /// <summary>
    /// 프리셋 미리보기용 주 화면 (Bounds의 픽셀 크기와 배율). 주 화면을 알려 주지 않으면(일부 리눅스 환경) 첫 화면,
    /// 화면이 하나도 없으면 0 → Core가 1920×1080, 배율 1로 계산한다.
    /// </summary>
    public static PreviewScreen PreviewScreenOf(Screens? screens) =>
        PreviewScreenOf(screens?.Primary, screens?.All,
            screen => new PreviewScreen(screen.Bounds.Width, screen.Bounds.Height, screen.Scaling));

    /// <summary>주 화면 → 첫 화면 → 0 순서로 고른다 (테스트용 internal: Avalonia Screen은 직접 만들 수 없다).</summary>
    internal static PreviewScreen PreviewScreenOf<T>(T? primary, IReadOnlyList<T>? all, Func<T, PreviewScreen> measure)
        where T : class =>
        (primary ?? (all is { Count: > 0 } ? all[0] : null)) is { } screen ? measure(screen) : new PreviewScreen(0, 0, 0);
}
