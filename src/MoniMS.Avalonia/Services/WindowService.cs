using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using MoniMS.Avalonia.Views;

namespace MoniMS.Avalonia.Services;

/// <summary>설정 창은 한 번에 하나만 띄운다.</summary>
public sealed class WindowService(IServiceProvider services)
{
    private ManagerWindow? _manager;

    public void ShowManager()
    {
        if (_manager is null)
        {
            var manager = services.GetRequiredService<ManagerWindow>();
            manager.Closed += (_, _) => _manager = null;
            _manager = manager;
            manager.Show();
        }
        if (_manager.WindowState == WindowState.Minimized)
            _manager.WindowState = WindowState.Normal;
        _manager.Activate();
    }
}
