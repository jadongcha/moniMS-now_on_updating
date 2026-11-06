using Avalonia.Headless.XUnit;
using MoniMS.Avalonia.ViewModels;
using MoniMS.Core.Desktop;
using MoniMS.Core.Localization;

namespace MoniMS.Avalonia.Tests;

public class ColorPickerViewModelTests
{
    private static readonly Rgb Accent = new(0x00, 0x78, 0xD4);

    private static ColorPickerViewModel Create(Action<string?>? changed = null) =>
        new("Color.Name.Graph", () => Accent, changed ?? (_ => { }));

    [Fact]
    public void Choosing_a_swatch_closes_and_reports_the_hex()
    {
        string? reported = null;
        var vm = Create(hex => reported = hex);
        vm.IsOpen = true;
        var swatch = vm.ColorSwatches[5];

        vm.SelectedSwatch = swatch;

        Assert.False(vm.IsOpen);
        Assert.Equal(swatch.Hex, reported);
        Assert.Equal(swatch.Hex, vm.Color);
        Assert.False(vm.UseWindowsAccent);
    }

    [Fact]
    public void Turning_off_accent_starts_from_the_accent_color()
    {
        string? reported = "unset";
        var vm = Create(hex => reported = hex);
        Assert.True(vm.UseWindowsAccent);

        vm.UseWindowsAccent = false;

        Assert.Equal(Accent.ToString(), reported);
        Assert.Equal(Accent.ToString(), vm.Color);
    }

    [Fact]
    public void Color_not_in_the_palette_shows_custom()
    {
        var vm = Create();

        vm.Load("#010203");

        Assert.Null(vm.SelectedSwatch);
        Assert.Equal("Custom · #010203", vm.Text);
    }

    [AvaloniaFact]
    public void Text_follows_the_language()
    {
        var vm = Create();
        try
        {
            Assert.Equal("Windows accent", vm.Text);
            Assert.Equal("Choose graph color", vm.ChooseText);

            Localizer.Instance.Apply(AppLanguage.Korean);
            vm.RefreshLanguage();

            Assert.Equal("Windows 강조색", vm.Text);
            Assert.Equal("그래프 색 고르기", vm.ChooseText);
        }
        finally
        {
            Localizer.Instance.Apply(AppLanguage.English);
        }
    }
}
