using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MoniMS.Avalonia.Services;
using MoniMS.Core.Desktop;
using MoniMS.Core.Presets;
using MoniMS.Core.Settings;

namespace MoniMS.Avalonia.Tests;

public sealed class TrayServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "moniMS-traysvc-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTrayIcon _icon = new();

    public TrayServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private TrayService Create()
    {
        var settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var notifier = new FakeNotifier();
        var presets = new PresetService(new MemoryPresetStore(_dir), new FakeWallpaper(), new FakeTheme(), new FakeIcons(),
            new FakeWidgetHost(), NullLogger<PresetService>.Instance);
        var applier = new PresetApplier(presets, settings, notifier, NullLogger<PresetApplier>.Instance);
        var widget = new TrayWidget(() => true, () => true, () => false, _ => { }, _ => { });
        var builder = new TrayMenuBuilder(presets, applier, settings, new TrayWidgets(widget, widget, widget, widget),
            new FakeCapabilities(), notifier, () => { }, () => { }, NullLogger<TrayMenuBuilder>.Instance);
        // 더블클릭은 이 시험에서 누르지 않으므로 창을 만들 서비스는 비워 둔다
        var windows = new WindowService(new ServiceCollection().BuildServiceProvider());
        return new TrayService(_icon, builder, windows);
    }

    [Fact]
    public void Show_sets_the_menu_and_shows_the_icon()
    {
        var tray = Create();

        tray.Show();

        Assert.NotNull(_icon.MenuProvider);
        Assert.Equal("MoniMS", _icon.MenuProvider!()[0].Text);
        Assert.Equal(1, _icon.Subscribers);
        Assert.Equal(1, _icon.Shows);
    }

    [Fact]
    public void Dispose_unsubscribes_and_disposes_the_icon()
    {
        var tray = Create();
        tray.Show();

        tray.Dispose();
        tray.Dispose(); // 서비스 공급자가 한 번 더 정리해도 괜찮다

        Assert.Equal(0, _icon.Subscribers);
        Assert.Null(_icon.MenuProvider);
        Assert.Equal(1, _icon.Disposes);
    }

    [AvaloniaFact]
    public void Notifier_logs_and_forwards_to_the_icon()
    {
        var log = new ListLogger<TrayNotifier>();
        var notifier = new TrayNotifier(_icon, log);

        notifier.Notify("Title", "Message");
        notifier.Notify("Error", "Broken", warning: true);

        Assert.Equal([("Title", "Message", false), ("Error", "Broken", true)], _icon.Notified);
        Assert.Equal([LogLevel.Information, LogLevel.Warning], log.Entries.Select(e => e.Level));
    }

    private sealed class FakeWidgetHost : IWidgetLayoutHost
    {
        public WidgetLayout GetCurrentLayout() => new();

        public void ApplyLayout(WidgetLayout layout)
        {
        }
    }
}
