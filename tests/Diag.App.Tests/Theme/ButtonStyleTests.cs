using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Diag.App.Theme;

namespace Diag.App.Tests.Theme;

public class ButtonStyleTests
{
    private static readonly string[] Kinds = ["primary", "secondary", "quiet", "danger"];

    private static ThemeVariant Variant(string theme) => theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;

    private static Button Make(string kind, string? size = null, string? content = "Run check", string? icon = null, bool enabled = true)
    {
        var button = new Button { Content = content, IsEnabled = enabled };
        button.Classes.Add(kind);
        if (size is not null)
        {
            button.Classes.Add(size);
        }

        if (icon is not null)
        {
            ButtonIcon.SetKey(button, icon);
        }

        return button;
    }

    private static Window Show(string theme, double width, params Control[] children)
    {
        var panel = new StackPanel { Spacing = 8, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        foreach (var child in children)
        {
            panel.Children.Add(child);
        }

        var window = new Window { Width = width, Height = 600, Content = panel, RequestedThemeVariant = Variant(theme) };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static Color Colour(Window window, string key)
    {
        Assert.True(window.TryFindResource(key, window.ActualThemeVariant, out var value), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(value).Color;
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

        var (high, low) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (high + 0.05) / (low + 0.05);
    }

    private static Border Face(Button button) =>
        button.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Face");

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Buttons_AllKindsHaveRegularHeight44(string theme)
    {
        var buttons = Kinds.Select(k => Make(k)).ToArray();
        Show(theme, 400, buttons);

        Assert.All(buttons, b => Assert.Equal(44, b.Bounds.Height));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Buttons_CompactIs36High(string theme)
    {
        var buttons = Kinds.Select(k => Make(k, "compact")).ToArray();
        Show(theme, 400, buttons);

        Assert.All(buttons, b => Assert.Equal(36, b.Bounds.Height));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Buttons_AllKindsHaveCornerRadius12(string theme)
    {
        var buttons = Kinds.Select(k => Make(k)).ToArray();
        Show(theme, 400, buttons);

        Assert.All(buttons, b => Assert.Equal(new CornerRadius(12), b.CornerRadius));
        Assert.All(buttons, b => Assert.Equal(new CornerRadius(12), Face(b).CornerRadius));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Button_WithIconKey_ShowsIconLeftOfLabel(string theme)
    {
        var button = Make("primary", icon: "Play");
        var window = Show(theme, 400, button);

        var icon = button.GetVisualDescendants().OfType<Icon>().Single();
        var text = button.GetVisualDescendants().OfType<TextBlock>().Single();
        var iconBounds = icon.TranslatePoint(default, window)!.Value;
        var textLeft = text.TranslatePoint(default, window)!.Value.X;

        Assert.Equal(new Size(18, 18), icon.Bounds.Size);
        Assert.True(icon.IsVisible);
        Assert.Equal(8, textLeft - (iconBounds.X + 18), 0.5);
    }

    [AvaloniaFact]
    public void Button_WithoutIconKey_HidesTheIcon()
    {
        var button = Make("primary");
        Show("Light", 400, button);

        var icon = button.GetVisualDescendants().OfType<Icon>().Single();
        Assert.False(icon.IsVisible);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void DisabledButton_LabelContrastIsAtLeast4_5(string theme)
    {
        var buttons = Kinds.Select(k => Make(k, enabled: false)).ToArray();
        var window = Show(theme, 400, buttons);
        var page = Colour(window, "Brush.Bg");

        foreach (var button in buttons)
        {
            var label = Assert.IsAssignableFrom<ISolidColorBrush>(button.Foreground).Color;
            var fill = Face(button).Background is ISolidColorBrush solid && solid.Color.A > 0 ? solid.Color : page;
            var ratio = Contrast(label, fill);
            Assert.True(ratio >= 4.5, $"{theme} {button.Classes.First()} disabled: {ratio:F2}:1");
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void EnabledButton_LabelContrastIsAtLeast4_5(string theme)
    {
        var buttons = Kinds.Select(k => Make(k)).ToArray();
        var window = Show(theme, 400, buttons);
        var page = Colour(window, "Brush.Bg");

        foreach (var button in buttons)
        {
            var label = Assert.IsAssignableFrom<ISolidColorBrush>(button.Foreground).Color;
            var fill = Face(button).Background is ISolidColorBrush solid && solid.Color.A > 0 ? solid.Color : page;
            var ratio = Contrast(label, fill);
            Assert.True(ratio >= 4.5, $"{theme} {button.Classes.First()}: {ratio:F2}:1");
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Button_LongLabelAtNarrowWidth_DoesNotOverlapIcon(string theme)
    {
        var button = Make("secondary", content: new string('W', 40), icon: "Play");
        button.Width = 160;
        var window = Show(theme, 400, button);

        var icon = button.GetVisualDescendants().OfType<Icon>().Single();
        var text = button.GetVisualDescendants().OfType<TextBlock>().Single();
        var iconRect = new Rect(icon.TranslatePoint(default, window)!.Value, icon.Bounds.Size);
        var textRect = new Rect(text.TranslatePoint(default, window)!.Value, text.Bounds.Size);
        var buttonRect = new Rect(button.TranslatePoint(default, window)!.Value, button.Bounds.Size);

        Assert.False(iconRect.Intersects(textRect));
        Assert.True(buttonRect.Contains(iconRect));
        Assert.True(textRect.Right <= buttonRect.Right + 0.5);
        Assert.Equal(TextTrimming.CharacterEllipsis, text.TextTrimming);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void SecondaryButton_BorderIsStrongOutline(string theme)
    {
        var button = Make("secondary");
        var window = Show(theme, 400, button);

        Assert.Equal(new Thickness(1.5), button.BorderThickness);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(button.BorderBrush);
        Assert.Equal(Colour(window, "Brush.BorderStrong"), brush.Color);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Button_WithUnknownIconKey_StillShowsItsLabel(string theme)
    {
        var button = Make("primary", icon: "NoSuchIcon");
        Show(theme, 400, button);

        var text = button.GetVisualDescendants().OfType<TextBlock>().Single();
        Assert.True(text.IsEffectivelyVisible);
        Assert.Equal("Run check", text.Text);
        Assert.True(text.Bounds.Width > 0);
        Assert.True(text.DesiredSize.Width > 0);
    }

    [AvaloniaTheory]
    [InlineData("Light", "primary")]
    [InlineData("Light", "secondary")]
    [InlineData("Light", "quiet")]
    [InlineData("Light", "danger")]
    [InlineData("Light", "card")]
    [InlineData("Dark", "primary")]
    [InlineData("Dark", "secondary")]
    [InlineData("Dark", "quiet")]
    [InlineData("Dark", "danger")]
    [InlineData("Dark", "card")]
    public void Button_FocusedByKeyboard_ShowsTheAccentRing(string theme, string kind)
    {
        var button = Make(kind);
        var window = Show(theme, 400, button);

        button.Focus(NavigationMethod.Tab);
        window.UpdateLayout();

        Assert.True(button.IsKeyboardFocusWithin || button.IsFocused);
        var ring = button.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Ring");
        Assert.True(ring.IsVisible);
        Assert.True(ring.Bounds.Width > 0);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(ring.BorderBrush);
        Assert.Equal(Colour(window, "Brush.Accent"), brush.Color);
        Assert.Equal(new Thickness(2), ring.BorderThickness);
    }

    [AvaloniaFact]
    public void Button_NotFocused_HasNoVisibleRing()
    {
        var button = Make("primary");
        Show("Light", 400, button);

        var ring = button.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Ring");
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(ring.BorderBrush).Color);
    }

    [AvaloniaFact]
    public void Spacing_ScaleIsDefined()
    {
        double[] expected = [4, 8, 12, 16, 24, 32];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(Application.Current!.TryGetResource($"Space.{i + 1}", null, out var value));
            Assert.Equal(expected[i], Assert.IsType<double>(value));
        }
    }
}
