using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 트레이 아이콘을 앱에 연결한다: 메뉴는 열 때마다 <see cref="TrayMenuBuilder"/>로 만들고, 두 번 누르면 설정 창을 띄운다.
/// 아이콘은 UI 스레드에서 보이고 지운다.
/// </summary>
public sealed class TrayService(ITrayIcon icon, TrayMenuBuilder builder, WindowService windows) : IDisposable
{
    private bool _shown;
    private bool _disposed;

    public void Show()
    {
        if (_disposed || _shown)
            return;
        _shown = true;
        icon.MenuProvider = builder.Build;
        icon.DoubleClicked += OnDoubleClicked;
        icon.Show();
    }

    /// <summary>아이콘을 지운다. 앱이 끝날 때 서비스보다 먼저 부르고, 서비스 공급자가 다시 불러도 괜찮다.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_shown)
        {
            icon.DoubleClicked -= OnDoubleClicked;
            icon.MenuProvider = null;
        }
        icon.Dispose();
    }

    private void OnDoubleClicked(object? sender, EventArgs e) => windows.ShowManager();
}
