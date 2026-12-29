using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MoniMS.Avalonia.Tests;

public class ThemeTests
{
    private static readonly string[] TokenKeys =
    {
        "AccentBrush", "AccentHoverBrush", "OnAccentBrush", "SurfaceBrush", "CardBrush", "InputBrush", "StrokeBrush",
        "StrongStrokeBrush", "TextBrush", "SubtleTextBrush", "HoverBrush", "SelectedBrush", "DangerBrush", "SwitchOffBrush",
    };

    private static ThemeVariant Variant(string name) => name == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    // 창에 컨트롤을 올려 스타일을 적용시킨 뒤 확인한다
    private static T Show<T>(T control) where T : Control
    {
        var window = new Window { Content = control };
        window.Show();
        return control;
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Every_color_token_exists_in_both_themes(string variant)
    {
        foreach (var key in TokenKeys)
        {
            Assert.True(Application.Current!.TryGetResource(key, Variant(variant), out var value), $"{key} ({variant})");
            Assert.IsAssignableFrom<IBrush>(value);
        }
    }

    [AvaloniaFact]
    public void Light_accent_matches_the_wpf_value()
    {
        Assert.True(Application.Current!.TryGetResource("AccentBrush", ThemeVariant.Light, out var value));

        Assert.Equal(Color.Parse("#2563EB"), ((ISolidColorBrush)value!).Color);
    }

    [AvaloniaFact]
    public void Primary_button_uses_the_accent_brush()
    {
        var original = Application.Current!.RequestedThemeVariant;
        try
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                Application.Current.RequestedThemeVariant = variant;
                var button = Show(new Button { Content = "x", Classes = { "primary" } });
                Assert.True(Application.Current.TryGetResource("AccentBrush", variant, out var accent));

                Assert.Equal(((ISolidColorBrush)accent!).Color, ((ISolidColorBrush)button.Background!).Color);
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void Card_has_padding_16_and_radius_8()
    {
        var card = Show(new Border { Classes = { "card" } });

        Assert.Equal(new Thickness(16), card.Padding);
        Assert.Equal(new CornerRadius(8), card.CornerRadius);
        Assert.Equal(new Thickness(1), card.BorderThickness);
    }

    [AvaloniaFact]
    public void Every_styled_control_builds_its_template_in_both_themes()
    {
        var original = Application.Current!.RequestedThemeVariant;
        try
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                Application.Current.RequestedThemeVariant = variant;
                var panel = new StackPanel();
                var toggle = new ToggleButton { Classes = { "toggle-switch" }, IsChecked = true };
                var check = new CheckBox { Content = "c", IsChecked = true };
                var combo = new ComboBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 };
                var list = new ListBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 };
                var tabs = new TabControl { ItemsSource = new[] { new TabItem { Header = "t" } } };
                panel.Children.Add(new Button { Content = "b", Classes = { "danger" } });
                panel.Children.Add(new TextBox { Text = "t" });
                panel.Children.Add(check);
                panel.Children.Add(toggle);
                panel.Children.Add(combo);
                panel.Children.Add(list);
                panel.Children.Add(tabs);
                var window = new Window { Content = panel };
                window.Show();
                window.UpdateLayout();

                // Fluent 템플릿이 아니라 우리 템플릿이 쓰였는지 (이름 붙인 요소로 확인)
                foreach (var (control, name) in new (Control, string)[]
                         { (panel.Children[0], "Bd"), (panel.Children[1], "Bd"), (check, "Box"), (toggle, "Track"), (combo, "Bd"), (list, "Bd"), (tabs, "Bd") })
                {
                    Assert.Contains(control.GetVisualDescendants().OfType<Border>(), b => b.Name == name);
                }

                Assert.True(toggle.IsChecked);
                Assert.True(combo.Bounds.Height > 0);
                Assert.Equal(32, combo.Bounds.Height);
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void Disabled_button_is_dimmed_to_045()
    {
        var button = Show(new Button { Content = "x", IsEnabled = false });

        Assert.Equal(0.45, button.Opacity);
    }

    [AvaloniaFact]
    public void Vertical_scrollbar_is_8px_wide_with_the_thumb_at_the_top_when_not_scrolled()
    {
        var viewer = new ScrollViewer { Height = 100, Width = 100, Content = new Border { Height = 400 } };
        Show(viewer);
        viewer.UpdateLayout();
        var bar = viewer.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical);
        var thumb = bar.GetVisualDescendants().OfType<Thumb>().First();

        Assert.Equal(8, bar.Bounds.Width);
        Assert.True(thumb.Bounds.Y < 1, $"thumb Y = {thumb.Bounds.Y}");
        Assert.True(thumb.Bounds.Height >= 24, $"bar={bar.Bounds} thumb={thumb.Bounds}");
    }

    [AvaloniaFact]
    public void Horizontal_scrollbar_uses_our_template_and_is_8px_tall()
    {
        var viewer = new ScrollViewer
        {
            Height = 100, Width = 100, HorizontalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new Border { Width = 400, Height = 10 },
        };
        Show(viewer);
        viewer.UpdateLayout();
        var bar = viewer.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Horizontal);

        Assert.Equal(8, bar.Bounds.Height);
        Assert.Contains(bar.GetVisualDescendants().OfType<Thumb>().First().GetVisualDescendants().OfType<Border>(), b => b.Name == "Bar");
    }

    [AvaloniaFact]
    public void Tab_header_font_size_is_13()
    {
        var tabs = new TabControl { ItemsSource = new[] { new TabItem { Header = "t" } } };
        Show(tabs);
        tabs.UpdateLayout();

        Assert.Equal(13, tabs.GetVisualDescendants().OfType<TabItem>().First().FontSize);
    }
}
