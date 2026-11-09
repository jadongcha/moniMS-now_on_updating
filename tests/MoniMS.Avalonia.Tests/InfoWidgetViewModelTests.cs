using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Localization;
using MoniMS.Core.Presets;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Avalonia.Tests;

public class InfoWidgetViewModelTests
{
    private static SystemSnapshot Snapshot(
        double cpu = 10,
        double? gpu = null,
        ulong? gpuMemory = null,
        bool shared = false,
        NetworkStatus? network = null,
        IReadOnlyList<SensorReading>? sensors = null) =>
        new(new DateTimeOffset(2026, 11, 9, 8, 30, 0, TimeSpan.Zero), cpu, 8UL << 30, 16UL << 30,
            gpu, gpuMemory, [new DiskUsage("C:", "OS", 100UL << 30, 40UL << 30)], network,
            TimeSpan.FromHours(26), sensors ?? [], shared);

    private static WidgetLayout Layout(params WidgetSection[] sections) => new() { Sections = [.. sections] };

    private static GaugeSectionViewModel Gauge(WidgetSection kind, StaticSystemInfo? info = null) =>
        Assert.IsType<GaugeSectionViewModel>(SectionViewModel.Create(kind, info ?? new FakeSystemMonitor().StaticInfo));

    [AvaloniaFact]
    public void Sections_follow_the_layout_and_keep_their_history()
    {
        var vm = new InfoWidgetViewModel(new FakeSystemMonitor());
        vm.ApplyLayout(Layout(WidgetSection.Cpu, WidgetSection.Memory));
        var cpu = vm.Sections[0];
        var memory = vm.Sections[1];

        vm.ApplyLayout(Layout(WidgetSection.Memory, WidgetSection.Cpu));

        Assert.Same(memory, vm.Sections[0]);
        Assert.Same(cpu, vm.Sections[1]);
    }

    [AvaloniaFact]
    public async Task Snapshot_from_a_background_thread_updates_on_the_ui_thread()
    {
        var monitor = new FakeSystemMonitor();
        var vm = new InfoWidgetViewModel(monitor);
        vm.ApplyLayout(Layout(WidgetSection.Cpu));

        await Task.Run(() => monitor.Raise(Snapshot(cpu: 42)));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("42%", ((GaugeSectionViewModel)vm.Sections[0]).PercentText);
    }

    [AvaloniaFact]
    public void Gauge_keeps_60_points_aligned_right()
    {
        var gauge = Gauge(WidgetSection.Cpu);
        var info = new FakeSystemMonitor().StaticInfo;

        for (var i = 0; i < 61; i++)
            gauge.Update(Snapshot(cpu: i), info);

        Assert.Equal(60, gauge.LinePoints.Count);
        Assert.Equal(59, gauge.LinePoints[^1].X);
        Assert.Equal(0, gauge.LinePoints[0].X);
        Assert.Equal(62, gauge.AreaPoints.Count);
    }

    [AvaloniaFact]
    public void Gauge_with_few_values_is_aligned_right()
    {
        var gauge = Gauge(WidgetSection.Cpu);

        gauge.Update(Snapshot(cpu: 30), new FakeSystemMonitor().StaticInfo);

        Assert.Single(gauge.LinePoints);
        Assert.Equal(59, gauge.LinePoints[0].X);
        Assert.Equal(70, gauge.LinePoints[0].Y);
    }

    [AvaloniaFact]
    public void Missing_percent_shows_dashes()
    {
        var gauge = Gauge(WidgetSection.Gpu);

        gauge.Update(Snapshot(gpu: null), new FakeSystemMonitor().StaticInfo);

        Assert.Equal("--", gauge.PercentText);
    }

    [AvaloniaFact]
    public void Temperature_is_null_without_a_sensor_and_formatted_with_one()
    {
        var gauge = Gauge(WidgetSection.Cpu);
        var info = new FakeSystemMonitor().StaticInfo;

        gauge.Update(Snapshot(), info);
        Assert.Null(gauge.TemperatureText);

        gauge.Update(Snapshot(sensors: [new SensorReading("CPU", SensorKind.Temperature, 61.4, SensorRole.Cpu)]), info);
        Assert.Equal("Temp 61°C", gauge.TemperatureText);
    }

    [AvaloniaTheory]
    [InlineData(true, 1UL << 30, 4UL << 30, null, "Shared memory 1.0 GB / 8.0 GB")]
    [InlineData(false, 1UL << 30, 4UL << 30, null, "VRAM 1.0 GB / 4.0 GB")]
    [InlineData(false, 1UL << 30, 0UL, null, "VRAM 1.0 GB")]
    [InlineData(false, null, 4UL << 30, null, "unavailable")]
    [InlineData(false, null, 4UL << 30, 50.0, "")]
    public void Gpu_detail_covers_shared_vram_and_unavailable(bool shared, ulong? used, ulong dedicated, double? gpu, string expected)
    {
        var info = new FakeSystemMonitor().StaticInfo with { Gpus = [new GpuAdapterInfo("GPU", dedicated)], TotalMemoryBytes = 16UL << 30 };
        var section = Gauge(WidgetSection.Gpu, info);

        section.Update(Snapshot(gpu: gpu, gpuMemory: used, shared: shared), info);

        Assert.Equal(expected, section.Detail);
    }

    [AvaloniaFact]
    public void Network_offline_and_gateway_text()
    {
        var info = new FakeSystemMonitor().StaticInfo;
        var network = Assert.IsType<NetworkSectionViewModel>(SectionViewModel.Create(WidgetSection.Network, info));

        network.Update(Snapshot(network: null), info);
        Assert.Equal("offline", network.Ip);
        Assert.Equal("-", network.Download);

        network.Update(Snapshot(network: new NetworkStatus("Ethernet", null, "10.0.0.1", 2048, 1024)), info);
        Assert.Equal("no IPv4", network.Ip);
        Assert.Equal("Ethernet · GW 10.0.0.1", network.Adapter);
        Assert.Equal("2.0 KB/s", network.Download);
    }

    [AvaloniaFact]
    public void Texts_follow_the_language_on_the_next_update()
    {
        var info = new FakeSystemMonitor().StaticInfo;
        var network = (NetworkSectionViewModel)SectionViewModel.Create(WidgetSection.Network, info);
        var cpu = Gauge(WidgetSection.Cpu);
        try
        {
            Localizer.Instance.Apply(AppLanguage.Korean);
            network.Update(Snapshot(network: null), info);
            cpu.Update(Snapshot(), info);

            Assert.Equal("오프라인", network.Ip);
            Assert.Equal("8스레드", cpu.Detail);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }

    [AvaloniaFact]
    public void FitToScreen_matches_WidgetSizing()
    {
        var vm = new InfoWidgetViewModel(new FakeSystemMonitor());
        vm.ApplyLayout(Layout(WidgetSection.Cpu));

        vm.FitToScreen(1920, 1080, 1.0);

        var (w, h, s) = WidgetSizing.Fit(vm.Width, vm.Height, vm.Scale, 1920, 1080, 1.0);
        Assert.Equal(w, vm.WindowWidth);
        Assert.Equal(h, vm.WindowHeight);
        Assert.Equal(s, vm.ContentScale);
    }

    [AvaloniaFact]
    public void ApplyLayout_clamps_out_of_range_values()
    {
        var vm = new InfoWidgetViewModel(new FakeSystemMonitor());
        var layout = Layout(WidgetSection.Cpu);
        layout.Width = 5000;
        layout.Scale = 9;
        layout.Opacity = -1;

        vm.ApplyLayout(layout);

        Assert.Equal(1200, vm.Width);
        Assert.Equal(2.5, vm.Scale);
        Assert.Equal(0, vm.Opacity);
    }
}
