using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using MoniMS.Avalonia.Imaging;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Avalonia.Views;
using MoniMS.Core;
using MoniMS.Core.Desktop;
using MoniMS.Core.Media;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Services;

/// <summary>설정 창은 한 번에 하나만 띄운다.</summary>
public sealed class WindowService(IServiceProvider services)
{
    private ManagerWindow? _manager;

    /// <summary>설정 창이 닫혔을 때. 리눅스는 이때 앱을 끝낸다 (Windows는 트레이에 남는다).</summary>
    public event EventHandler? ManagerClosed;

    public void ShowManager()
    {
        if (_manager is null)
        {
            var manager = services.GetRequiredService<ManagerWindow>();
            // 사진 크기 슬라이더 최댓값에 화면 너비가 필요해서 창을 먼저 만들고 view model을 붙인다.
            // 창이 닫히면 창이 view model의 구독을 푼다 (ManagerWindow.OnClosed).
            // 미리보기는 만들 때마다 지금의 주 화면을 읽는다 (해상도·배율이 바뀌어도 맞게).
            manager.DataContext = CreateManagerViewModel(services, ManagerWindow.VirtualScreenWidth(manager.Screens),
                () => ManagerWindow.PreviewScreenOf(manager.Screens));
            manager.Closed += (_, _) =>
            {
                _manager = null;
                ManagerClosed?.Invoke(this, EventArgs.Empty);
            };
            _manager = manager;
            manager.Show();
        }
        if (_manager.WindowState == WindowState.Minimized)
            _manager.WindowState = WindowState.Normal;
        _manager.Activate();
    }

    /// <summary>
    /// 설정 창 view model. 탭 view model은 창마다 새로 만든다 (닫힐 때 구독을 풀기 때문).
    /// 테마 적용 동작과 화면 정보가 필요해서 DI에 등록하지 않고 여기서 만든다.
    /// </summary>
    /// <param name="previewScreen">프리셋 미리보기용 현재 주 화면 (<see cref="ManagerWindow.PreviewScreenOf"/>).</param>
    public static ManagerViewModel CreateManagerViewModel(IServiceProvider services, double screenWidth, Func<PreviewScreen> previewScreen)
    {
        var dialogs = services.GetRequiredService<IDialogService>();
        var theme = services.GetRequiredService<IThemeService>();
        return new ManagerViewModel(
            services.GetRequiredService<PresetService>(),
            services.GetRequiredService<InfoWidgetController>(),
            services.GetRequiredService<PresetApplier>(),
            services.GetRequiredService<ISettingsStore>(),
            services.GetRequiredService<UpdateService>(),
            new ImageWidgetViewModel(services.GetRequiredService<ImageWidgetController>(), dialogs,
                services.GetRequiredService<ImageLoader>(), screenWidth),
            theme,
            new FileWidgetSettingsViewModel(services.GetRequiredService<FileWidgetController>(), dialogs,
                services.GetRequiredService<FileIconCache>()),
            new MediaWidgetSettingsViewModel(services.GetRequiredService<MediaWidgetController>(),
                services.GetRequiredService<IMediaSessionSource>(), theme),
            services.GetRequiredService<IStartupRegistration>(),
            dialogs,
            services.GetRequiredService<IPlatformCapabilities>(),
            AppTheme.Apply,
            services.GetRequiredService<ImageLoader>(),
            previewScreen);
    }
}
