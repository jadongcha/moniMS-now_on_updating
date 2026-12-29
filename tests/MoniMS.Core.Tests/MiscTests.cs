using MoniMS.Core.Presets;
using MoniMS.Core.SystemInfo;

namespace MoniMS.Core.Tests;

public class MiscTests
{
    [Theory]
    [InlineData(512, "512 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(17179869184d, "16.0 GB")]
    public void Format_bytes(double bytes, string expected) => Assert.Equal(expected, Format.Bytes(bytes));

    [Theory]
    [InlineData(58.4, "58°C")]
    [InlineData(58.6, "59°C")]
    [InlineData(-5, "-5°C")]
    public void Format_temperature_rounds_to_whole_degrees(double celsius, string expected) =>
        Assert.Equal(expected, Format.Temperature(celsius));

    [Fact]
    public void Temperature_line_shows_the_value() => Assert.Equal("Temp 58°C", Format.TemperatureLine(58.4));

    [Fact]
    public void Temperature_line_is_null_without_a_value_so_the_widget_can_hide_it() => Assert.Null(Format.TemperatureLine(null));

    [Theory]
    [InlineData(1, 2, 38, "1 day, 2 hours, 38 mins")]
    [InlineData(3, 1, 1, "3 days, 1 hour, 1 min")]
    [InlineData(0, 0, 0, "0 hours, 0 mins")]
    public void Uptime_uses_singular_for_one(int days, int hours, int minutes, string expected) =>
        Assert.Equal(expected, Format.Uptime(new TimeSpan(days, hours, minutes, 0)));

    [Fact]
    public void Data_folder_is_MoniMS_under_the_user_config_folder()
    {
        Assert.True(Path.IsPathRooted(AppPaths.DataDirectory));
        Assert.Equal("MoniMS", Path.GetFileName(AppPaths.DataDirectory));
        // Windows는 예전과 같이 %APPDATA%\MoniMS여야 한다
        if (OperatingSystem.IsWindows())
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoniMS"), AppPaths.DataDirectory);
    }

    [Fact]
    public void Data_folder_is_absolute_and_named_MoniMS()
    {
        Assert.True(Path.IsPathRooted(AppPaths.DataDirectory));
        Assert.Equal("MoniMS", Path.GetFileName(AppPaths.DataDirectory));
    }

    [Fact]
    public void Data_folder_falls_back_to_dot_config_under_home_when_app_data_is_empty()
    {
        var home = Path.Combine(Path.GetTempPath(), "fake-home");
        var result = AppPaths.ComputeDataDirectory("", home);
        Assert.Equal(Path.Combine(home, ".config", "MoniMS"), result);
        Assert.True(Path.IsPathRooted(result));
    }

    [Fact]
    public void Data_folder_uses_app_data_when_present()
    {
        var appData = Path.Combine(Path.GetTempPath(), "fake-appdata");
        Assert.Equal(Path.Combine(appData, "MoniMS"), AppPaths.ComputeDataDirectory(appData, Path.GetTempPath()));
    }

    [Fact]
    public void Data_folder_stays_absolute_even_without_app_data_and_home() =>
        Assert.True(Path.IsPathRooted(AppPaths.ComputeDataDirectory("", "")));

    [Fact]
    public void WidgetLayout_clone_is_deep_for_sections()
    {
        var a = new WidgetLayout();
        var b = a.Clone();
        b.Sections.Clear();
        Assert.NotEmpty(a.Sections);
    }
}

public class SettingsMigrationTests
{
    [Fact]
    public void Old_settings_get_new_default_widget_size()
    {
        var s = new MoniMS.Core.Settings.AppSettings { Widget = new WidgetLayout { Width = 320, Height = 300 } };
        Assert.True(MoniMS.Core.Settings.SettingsStore.Migrate(s));
        Assert.Equal((478d, 695d), (s.Widget.Width, s.Widget.Height));
        Assert.False(MoniMS.Core.Settings.SettingsStore.Migrate(s)); // 한 번만
    }

    [Fact]
    public void Defaults_are_478_by_695() => Assert.Equal((478d, 695d), (new WidgetLayout().Width, new WidgetLayout().Height));

    [Fact]
    public void Old_default_width_is_upgraded_but_custom_width_is_kept()
    {
        var s = new MoniMS.Core.Settings.AppSettings { Version = 2 };
        s.Widget.Width = 550;
        s.Widget.Height = 650;
        Assert.True(MoniMS.Core.Settings.SettingsStore.Migrate(s));
        Assert.Equal((478d, 695d), (s.Widget.Width, s.Widget.Height));

        var custom = new WidgetLayout { Width = 600 };
        Assert.False(custom.UpgradeLegacySize());
        Assert.Equal(600d, custom.Width);
    }

    [Fact]
    public void Default_widget_takes_33_percent_of_the_screen_width()
    {
        var (w, h, _) = WidgetSizing.Fit(WidgetLayout.DefaultWidth, WidgetLayout.DefaultHeight, 1, 1920, 1080, 1.0);
        Assert.Equal(0.332, w / 1920, 3);
        Assert.Equal(0.772, h / 1080, 3);
    }

    [Fact]
    public void PresetPartsSupport_matches_capabilities()
    {
        Assert.Equal(PresetParts.All, PresetPartsSupport.For(new Caps(true)));
        // 리눅스: 배경화면·테마·아이콘·음악이 안 되고 위젯 셋만 된다
        Assert.Equal(PresetParts.Widget | PresetParts.ImageWidget | PresetParts.FileWidget, PresetPartsSupport.For(new Caps(false)));
    }

    private sealed class Caps(bool all) : IPlatformCapabilities
    {
        public bool SupportsDesktopIcons => all;
        public bool SupportsPerAppVolume => all;
        public bool SupportsWallpaper => all;
        public bool SupportsThemeColors => all;
        public bool SupportsMediaSessions => all;
        public bool SupportsStartupRegistration => all;
        public bool SupportsFileActions => all;
    }
}
