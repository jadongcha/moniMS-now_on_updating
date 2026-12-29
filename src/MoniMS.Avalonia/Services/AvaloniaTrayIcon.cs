using Avalonia.Controls;
using Microsoft.Extensions.Logging;
using MoniMS.Core.Tray;

namespace MoniMS.Avalonia.Services;

/// <summary>
/// 리눅스 트레이 아이콘 (Avalonia <see cref="TrayIcon"/>, D-Bus StatusNotifierItem).
/// Avalonia 트레이에는 더블클릭과 알림 풍선이 없어서 클릭을 <see cref="DoubleClicked"/>로 보내고, 알림은 로그만 남긴다
/// (실제 알림은 Phase 4~5 가상 머신에서 다시 본다). 메뉴는 열기 전 갱신 요청(NeedsUpdate) 때마다 다시 만든다.
/// 아이콘은 <see cref="Show"/>에서 만든다. UI 스레드에서 다룬다.
/// </summary>
public sealed class AvaloniaTrayIcon(ILogger<AvaloniaTrayIcon> logger) : ITrayIcon
{
    private TrayIcon? _tray;
    private NativeMenu? _menu;
    private bool _disposed;

    public Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }

    public event EventHandler? DoubleClicked;

    public void Show()
    {
        if (_disposed || _tray is not null)
            return;
        try
        {
            _menu = new NativeMenu();
            _menu.NeedsUpdate += OnNeedsUpdate;
            // 갱신 요청 없이 바로 여는 트레이 호스트도 있어서 처음 한 번은 미리 만든다
            Rebuild();

            _tray = new TrayIcon { ToolTipText = "MoniMS", Menu = _menu };
            _tray.Clicked += OnClicked;
            try
            {
                using var stream = new MemoryStream(AppIcon.ReadBytes());
                _tray.Icon = new WindowIcon(stream);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not load the tray icon image");
            }
            _tray.IsVisible = true;
        }
        catch (Exception ex)
        {
            // 트레이가 없는 데스크톱(GNOME 기본 등)에서도 앱은 계속 돈다 (설정 창을 닫으면 끝난다)
            logger.LogWarning(ex, "Showing the tray icon failed");
        }
    }

    public void Notify(string title, string message, bool warning)
    {
        // 알림 내용은 TrayNotifier가 이미 로그에 남긴다
        logger.LogInformation("Tray notifications are not shown on this platform: {Title}", title);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_menu is not null)
            _menu.NeedsUpdate -= OnNeedsUpdate;
        if (_tray is not null)
        {
            _tray.Clicked -= OnClicked;
            try
            {
                _tray.IsVisible = false;
                _tray.Dispose();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Removing the tray icon failed");
            }
        }
        _tray = null;
        _menu = null;
    }

    private void OnClicked(object? sender, EventArgs e) => DoubleClicked?.Invoke(this, EventArgs.Empty);

    private void OnNeedsUpdate(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (_menu is null)
            return;
        try
        {
            Fill(_menu, MenuProvider?.Invoke() ?? []);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Building the tray menu failed");
        }
    }

    /// <summary>메뉴 항목을 Avalonia NativeMenu로 바꾼다. 굵게(머리글)는 D-Bus 메뉴에 없어서 보통 글자로 보인다.</summary>
    internal static void Fill(NativeMenu menu, IReadOnlyList<TrayMenuItem> items)
    {
        menu.Items.Clear();
        foreach (var item in items)
            menu.Items.Add(Convert(item));
    }

    private static NativeMenuItemBase Convert(TrayMenuItem item)
    {
        if (item.IsSeparator)
            return new NativeMenuItemSeparator();

        var native = new NativeMenuItem(item.Text)
        {
            IsEnabled = item.IsEnabled,
            ToggleType = item.IsChecked ? MenuItemToggleType.CheckBox : MenuItemToggleType.None,
            IsChecked = item.IsChecked,
        };
        if (item.Children is { } children)
        {
            var sub = new NativeMenu();
            Fill(sub, children);
            native.Menu = sub;
        }
        else if (item.Click is { } click)
        {
            native.Click += (_, _) => click();
        }
        return native;
    }
}
