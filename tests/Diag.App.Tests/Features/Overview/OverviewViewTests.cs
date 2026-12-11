using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Diag.App.Theme;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Diag.App.Features.Overview;
using Diag.App.Features.Settings;
using Diag.App.Resources;
using Diag.App.Tests.Support;

namespace Diag.App.Tests.Features.Overview;

public class OverviewViewTests
{
    private static async Task<(Window Window, SessionFixture Fixture)> ShowAsync(string theme, bool demo)
    {
        Application.Current!.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var fixture = new SessionFixture();
        var session = demo ? await fixture.OpenDemoAsync() : await fixture.OpenRealAsync();
        var vm = new OverviewViewModel(session, TimeProvider.System, DistanceUnit.Kilometres);
        await vm.LoadAsync(CancellationToken.None);
        vm.AttachRunHealthCheck(() => Task.CompletedTask);
        var window = new Window { Width = 1040, Height = 800, Content = new OverviewView { DataContext = vm } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, fixture);
    }

    private static List<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Demo_ShowsTheHeroThreeCardsAndTheDemoLabel(string theme)
    {
        var (window, fixture) = await ShowAsync(theme, demo: true);
        await using var _ = fixture;
        var texts = Texts(window);

        Assert.Contains(Text.Get("Overview.Hero.Title"), texts);
        Assert.Contains(Text.Get("Overview.Card.Problems"), texts);
        Assert.Contains(Text.Get("Overview.Card.NextService"), texts);
        Assert.Contains(Text.Get("Overview.Card.Battery"), texts);
        Assert.Contains("12.6 V · demo value", texts);
        Assert.Contains("Last check: 12 days ago · 2 problems found", texts);
    }

    [AvaloniaFact]
    public async Task Real_ShowsNotAvailable_AndNeverANumberForBatteryOrService()
    {
        var (window, fixture) = await ShowAsync("Light", demo: false);
        await using var _ = fixture;
        var texts = Texts(window);

        Assert.Equal(2, texts.Count(t => t == Text.Get("Overview.NotAvailable"))); // next service and battery
        Assert.DoesNotContain(texts, t => t.Contains("demo value"));
    }

    [AvaloniaFact]
    public async Task TheRunButtonIsOn_AndTheOtherQuickActionsAreShownButDisabled()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;

        var buttons = window.GetVisualDescendants().OfType<Button>().ToList();

        Assert.Contains(buttons, b => b.Content as string == Text.Get("Overview.RunCheck") && b.IsEnabled);
        Assert.Contains(buttons, b => b.Content as string == Text.Get("Overview.Action.Clear") && !b.IsEnabled);
        Assert.All(buttons.Where(b => b.Content as string != Text.Get("Overview.RunCheck")), b => Assert.False(b.IsEnabled));
    }

    private static Button ButtonWith(Window window, string title) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == title);

    [AvaloniaFact]
    public async Task Cards_ShowIconsInRoundedSquares()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;

        var icons = window.GetVisualDescendants().OfType<Icon>().Where(i => i.Size == 20).ToList();
        foreach (var key in new[] { "TriangleAlert", "Droplet", "BatteryMedium" })
        {
            var icon = Assert.Single(icons, i => i.Key == key);
            var holder = Assert.IsType<Border>(icon.GetVisualParent());
            Assert.Equal(40, holder.Bounds.Width);
            Assert.Equal(40, holder.Bounds.Height);
            Assert.Equal(new CornerRadius(12), holder.CornerRadius);
        }

        var texts = Texts(window);
        Assert.DoesNotContain("!", texts);
        Assert.DoesNotContain("⚙", texts);
        Assert.DoesNotContain("⚡", texts);
    }

    [AvaloniaFact]
    public async Task RunHealthCheck_IsPrimaryWithPlayIcon()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;

        var button = ButtonWith(window, Text.Get("Overview.RunCheck"));

        Assert.Contains("primary", button.Classes);
        Assert.Equal("Play", ButtonIcon.GetKey(button));
    }

    [AvaloniaFact]
    public async Task QuickActions_AreSecondaryRegularButtonsWithEraserRotateAndBatteryIcons()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;

        var expected = new (string Title, string Icon)[]
        {
            (Text.Get("Overview.Action.Clear"), "Eraser"),
            (Text.Get("Overview.Action.Reset"), "RotateCcw"),
            (Text.Get("Overview.Action.Battery"), "BatteryCharging"),
        };
        foreach (var (title, icon) in expected)
        {
            var button = ButtonWith(window, title);
            Assert.Contains("secondary", button.Classes);
            Assert.DoesNotContain("compact", button.Classes);
            Assert.Equal(icon, ButtonIcon.GetKey(button));
            Assert.Equal(44, button.Bounds.Height);
        }
    }

    [AvaloniaFact]
    public async Task QuickActions_WhenDisabled_LabelContrastAtLeast4_5()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;
        Assert.True(window.TryFindResource("Brush.Bg", window.ActualThemeVariant, out var bg));
        var page = Assert.IsAssignableFrom<ISolidColorBrush>(bg).Color;

        foreach (var title in new[] { Text.Get("Overview.Action.Clear"), Text.Get("Overview.Action.Reset"), Text.Get("Overview.Action.Battery") })
        {
            var button = ButtonWith(window, title);
            var label = Assert.IsAssignableFrom<ISolidColorBrush>(button.Foreground).Color;
            var ratio = Contrast(label, page);
            Assert.True(ratio >= 4.5, $"{title}: {ratio:F2}:1");
        }
    }

    private static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }

        return (Math.Max(L(a), L(b)) + 0.05) / (Math.Min(L(a), L(b)) + 0.05);
    }

    [AvaloniaFact]
    public async Task Overview_AtMinWidth1000_ThreeCardsDoNotOverlap()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;
        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var rects = window.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Classes.Contains("card") && b.GetVisualDescendants().OfType<Icon>().Any(i => i.Size == 20))
            .Select(b => new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size)).OrderBy(r => r.X).ToList();

        Assert.Equal(3, rects.Count);
        for (var i = 1; i < rects.Count; i++)
        {
            Assert.True(rects[i].X - rects[i - 1].Right >= 24 - 0.5, $"gap {rects[i].X - rects[i - 1].Right}");
        }
    }

    [AvaloniaFact]
    public async Task ProblemsCard_ShowsSecondLineWhenLastCheckExists()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;

        Assert.Contains(((OverviewViewModel)((OverviewView)window.Content!).DataContext!).ProblemsDetailText, Texts(window));
    }

    [AvaloniaFact]
    public async Task ProblemsCard_HidesSecondLineWhenNoCheck()
    {
        var (window, fixture) = await ShowAsync("Light", demo: false);
        await using var _ = fixture;

        Assert.DoesNotContain(Texts(window), t => t.Contains("control units checked"));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task QuickActions_WithLongLabelsAt1000_WrapAndAreNotClipped(string theme)
    {
        var (window, fixture) = await ShowAsync(theme, demo: true);
        await using var _ = fixture;
        var titles = new[] { Text.Get("Overview.Action.Clear"), Text.Get("Overview.Action.Reset"), Text.Get("Overview.Action.Battery") };
        var buttons = titles.Select(t => ButtonWith(window, t)).ToList();
        for (var i = 0; i < buttons.Count; i++)
        {
            buttons[i].Content = new string((char)('A' + i), 40);
        }

        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var panel = Assert.IsType<WrapPanel>(buttons[0].GetVisualParent());
        var container = new Rect(panel.TranslatePoint(default, window)!.Value, panel.Bounds.Size);
        var rects = buttons.Select(b => new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size)).ToList();

        Assert.All(rects, r => Assert.True(container.Contains(r.TopLeft) && r.Right <= container.Right + 0.5 && r.Bottom <= container.Bottom + 0.5, $"{r} outside {container}"));
        Assert.True(rects.Select(r => r.Y).Distinct().Count() >= 2, "the row did not wrap to a second line");
    }

    [AvaloniaFact]
    public async Task Hero_WithALongButtonLabelAt1000_KeepsTheTextColumnReadable()
    {
        var (window, fixture) = await ShowAsync("Light", demo: true);
        await using var _ = fixture;
        var run = ButtonWith(window, Text.Get("Overview.RunCheck"));
        run.Content = new string('W', 40);
        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Text.Get("Overview.Hero.Title"));
        var titleRect = new Rect(title.TranslatePoint(default, window)!.Value, title.Bounds.Size);
        var buttonRect = new Rect(run.TranslatePoint(default, window)!.Value, run.Bounds.Size);

        Assert.True(titleRect.Width >= 200, $"title column {titleRect.Width}");
        Assert.True(buttonRect.Right <= window.Bounds.Width, "hero button is clipped");
        Assert.False(titleRect.Intersects(buttonRect));
    }
}
