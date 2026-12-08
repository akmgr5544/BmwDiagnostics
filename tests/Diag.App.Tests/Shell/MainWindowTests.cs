using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Diag.App.Theme;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using Diag.App.Resources;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App.Tests.Shell;

public class MainWindowTests
{
    private static (MainWindow Window, ShellViewModel Shell) Create(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var services = ((App)Application.Current).Services;
        var window = services.GetRequiredService<MainWindow>();
        window.Show();
        return (window, services.GetRequiredService<ShellViewModel>());
    }

    private static List<string> Texts(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void BeforeConnecting_ShowsTheSidebarTheNotConnectedBoxAndTheConnectScreen(string theme)
    {
        var (window, shell) = Create(theme);
        shell.DisconnectAsync().GetAwaiter().GetResult();
        var texts = Texts(window);

        Assert.Contains(Text.Get("App.Title"), texts);
        Assert.Contains(Text.Get("Nav.Overview"), texts);
        Assert.Contains(Text.Get("Nav.Settings"), texts);
        Assert.Contains(Text.Get("Shell.NotConnected"), texts);
        Assert.Contains(Text.Get("App.Independent"), texts);
        Assert.Contains(Text.Get("Connect.Title"), texts);
        Assert.DoesNotContain(Text.Get("Shell.DemoBanner"), texts);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task InDemo_ShowsTheDemoBannerAndTheOverview(string theme)
    {
        var (window, shell) = Create(theme);
        await using var fixture = new SessionFixture();

        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        var texts = Texts(window);

        Assert.Contains(Text.Get("Shell.DemoBanner"), texts);
        Assert.Contains(Text.Get("Shell.Connected"), texts);
        Assert.Contains(Text.Get("Overview.Hero.Title"), texts);

        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task TheSidebarItemsOtherThanOverview_AreDisabledInTheRunningWindow()
    {
        var (window, shell) = Create("Light");
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        Texts(window);

        var items = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();

        Assert.Equal(6, items.Count);
        Assert.Equal([true, false, false, false, false, false], items.Select(i => i.IsEnabled));
        await shell.DisconnectAsync();
    }

    private static Color ColourOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static Color Token(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value), key);
        return ColourOf((IBrush)value!);
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte v)
        {
            var c = v / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static double L(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        return (Math.Max(L(a), L(b)) + 0.05) / (Math.Min(L(a), L(b)) + 0.05);
    }

    /// <summary>The one control with this name that is on screen (the card's body exists once per card kind, only one kind is shown).</summary>
    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static List<ListBoxItem> NavItems(Window window)
    {
        Texts(window);
        return window.GetVisualDescendants().OfType<ListBoxItem>().ToList();
    }

    [AvaloniaFact]
    public void Sidebar_EveryItemShowsItsIcon()
    {
        var (window, shell) = Create("Light");
        shell.DisconnectAsync().GetAwaiter().GetResult();

        var keys = NavItems(window).Select(i => i.GetVisualDescendants().OfType<Icon>().Single().Key).ToList();

        Assert.Equal(["LayoutDashboard", "Activity", "TriangleAlert", "Gauge", "Wrench", "Settings"], keys);
        Assert.Equal(shell.Items.Select(i => i.IconKey), keys);
    }

    [AvaloniaFact]
    public void Logo_ShowsActivityIconNotAHeart()
    {
        var (window, shell) = Create("Light");
        shell.DisconnectAsync().GetAwaiter().GetResult();

        Assert.Equal("Activity", Named<Icon>(window, "LogoIcon").Key);
        Assert.DoesNotContain("\u2665", Texts(window));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void LogoSquare_UsesAccentFill(string theme)
    {
        var (window, _) = Create(theme);

        var square = Assert.IsType<Border>(Named<Icon>(window, "LogoIcon").GetVisualParent());
        Assert.True(window.TryFindResource("Brush.AccentFill", window.ActualThemeVariant, out var fill));
        var background = Assert.IsAssignableFrom<ISolidColorBrush>(square.Background);
        Assert.Equal(Assert.IsAssignableFrom<ISolidColorBrush>(fill).Color, background.Color);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void DisabledSidebarItem_TextContrastIsAtLeast4_5(string theme)
    {
        var (window, shell) = Create(theme);
        shell.DisconnectAsync().GetAwaiter().GetResult();
        var surface = Token("Brush.Surface");

        foreach (var item in NavItems(window))
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(1.0, item.Opacity);
            var text = item.GetVisualDescendants().OfType<TextBlock>().Single();
            var icon = item.GetVisualDescendants().OfType<Icon>().Single();
            Assert.Equal(Token("Brush.MutedDisabled"), ColourOf(text.Foreground));
            Assert.Equal(Token("Brush.MutedDisabled"), ColourOf(icon.Foreground));
            Assert.True(Contrast(ColourOf(text.Foreground), surface) >= 4.5, theme);
        }
    }

    [AvaloniaFact]
    public async Task Sidebar_HasNoGreenConnectionBox()
    {
        var (window, shell) = Create("Light");
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenRealAsync());
        var texts = Texts(window);

        Assert.DoesNotContain(Text.Get("Shell.Disconnect"), texts);
        Assert.DoesNotContain(shell.StatusText, texts); // the details line lives only in the card's menu
        Assert.Contains(Text.Get("App.Independent"), texts);
        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public void CarCard_WhenIdle_ShowsNotConnectedPressLookAmberDotAndNoMenu()
    {
        var (window, shell) = Create("Light");
        shell.DisconnectAsync().GetAwaiter().GetResult();
        var texts = Texts(window);

        var card = Named<Border>(window, "CarCardIdle");
        Assert.True(card.IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "CarCard" && b.IsEffectivelyVisible);
        Assert.Equal(Text.Get("Shell.PressLook"), shell.StatusText);
        Assert.Contains(Text.Get("Shell.NotConnected"), texts);
        Assert.Contains(Text.Get("Shell.PressLook"), texts);
        Assert.Equal(Token("Brush.Warn"), ColourOf(Named<Ellipse>(window, "CarCardDot").Fill));
        Assert.Equal(Token("Brush.Border"), ColourOf(card.BorderBrush));
        Assert.Equal(new Thickness(1.5), card.BorderThickness);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Icon>(), i => i.Name == "CarCardChevron" && i.IsEffectivelyVisible);
        Assert.Equal(0, card.BoxShadow.Count);
    }

    [AvaloniaFact]
    public async Task CarCard_WhenConnected_ShowsGreenDotAndChevron()
    {
        var (window, shell) = Create("Light");
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        var texts = Texts(window);

        Assert.True(Named<Button>(window, "CarCard").IsEffectivelyVisible);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "CarCardIdle" && b.IsEffectivelyVisible);
        Assert.Equal(Token("Brush.Ok"), ColourOf(Named<Ellipse>(window, "CarCardDot").Fill));
        Assert.True(Named<Icon>(window, "CarCardChevron").IsEffectivelyVisible);
        Assert.Equal("ChevronDown", Named<Icon>(window, "CarCardChevron").Key);
        Assert.Contains(Text.Get("Overview.DemoCar"), texts);
        Assert.Contains(Text.Get("Shell.Connected"), texts);
        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task CarCard_WhenConnected_MenuContainsDisconnectWithUnplugIcon()
    {
        var (window, shell) = Create("Light");
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenRealAsync());
        Texts(window);
        var button = Named<Button>(window, "CarCard");
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);

        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var items = flyout.Items.OfType<MenuItem>().ToList();

        Assert.Equal(2, items.Count);
        Assert.Equal(shell.StatusText, items[0].Header);
        var disconnect = items[1];
        Assert.Equal(Text.Get("Shell.Disconnect"), disconnect.Header);
        Assert.Equal("Unplug", Assert.IsType<Icon>(disconnect.Icon).Key);
        Assert.Equal(Token("Brush.Stop"), ColourOf(disconnect.Foreground));
        Assert.Same(shell.DisconnectCommand, disconnect.Command);
        await shell.DisconnectCommand.ExecuteAsync(null); // what choosing the item runs
        flyout.Hide();

        Assert.False(shell.IsConnected);
        Assert.Contains(Text.Get("Connect.Title"), Texts(window));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task CarCardMenu_DisconnectLabelAndIconAreDrawnInStopColour_AndTheMenuIsACard(string theme)
    {
        var (window, shell) = Create(theme);
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        Texts(window);
        var button = Named<Button>(window, "CarCard");
        Assert.Equal(Text.Get("Shell.ConnectionMenu"), Avalonia.Automation.AutomationProperties.GetName(button));
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);

        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var items = flyout.Items.OfType<MenuItem>().ToList();
        var label = items[1].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Text.Get("Shell.Disconnect"));
        var icon = items[1].GetVisualDescendants().OfType<Icon>().Single();
        var details = items[0].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == shell.StatusText);
        var presenter = items[1].FindAncestorOfType<MenuFlyoutPresenter>()!;

        Assert.Equal(Token("Brush.Stop"), ColourOf(label.Foreground));
        Assert.Equal(Token("Brush.Stop"), ColourOf(icon.Foreground));
        Assert.Equal(Token("Brush.Muted"), ColourOf(details.Foreground));
        Assert.Equal(Token("Brush.Surface"), ColourOf(presenter.Background));
        Assert.Equal(new CornerRadius(12), presenter.CornerRadius);
        Assert.True(presenter.MinWidth >= 200);
        flyout.Hide();
        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task CarCard_LongNameAt1000Wide_TrimsAndKeepsChevronVisible()
    {
        var (window, shell) = Create("Light");
        window.Width = 1000;
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        Texts(window);
        var name = Named<TextBlock>(window, "CarCardName");
        name.Text = new string('W', 200);
        window.UpdateLayout();

        var card = Named<Button>(window, "CarCard");
        var chevron = Named<Icon>(window, "CarCardChevron");
        var chevronBox = chevron.TranslatePoint(new Point(0, 0), card)!.Value;
        Assert.Equal(TextTrimming.CharacterEllipsis, name.TextTrimming);
        Assert.True(chevronBox.X + chevron.Bounds.Width <= card.Bounds.Width, "the chevron is pushed out of the card");
        Assert.True(name.Bounds.Width < 200, "the name did not shrink");
        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task CarCard_HasStrongOutlineLikeSecondaryButton()
    {
        var (window, shell) = Create("Light");
        await using var fixture = new SessionFixture();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        Texts(window);
        var card = Named<Button>(window, "CarCard");

        var face = card.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Face");

        Assert.Equal(Token("Brush.BorderStrong"), ColourOf(face.BorderBrush));
        Assert.Equal(new Thickness(1.5), face.BorderThickness);
        Assert.Equal(new CornerRadius(12), face.CornerRadius);
        Assert.Equal(Token("Brush.Surface"), ColourOf(face.Background));
        Assert.Equal(new Thickness(8), face.Padding);
        Assert.True(face.BoxShadow.Count > 0);
        await shell.DisconnectAsync();
    }

    private sealed class FakeDialogs(bool answer) : IDialogService
    {
        public Task<bool> ConfirmAsync(string message, CancellationToken ct = default) => Task.FromResult(answer);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition(), "the window did not react in time");
    }

    [AvaloniaFact]
    public async Task Closing_NothingRunning_ClosesTheWindow_AndReleasesTheSession()
    {
        await using var fixture = new SessionFixture();
        var tracker = new OperationTracker();
        var shell = fixture.CreateShell(tracker);
        var window = new MainWindow(shell, new CloseGuard(tracker, new FakeDialogs(answer: false)));
        window.Show();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());

        window.Close();
        await WaitUntilAsync(() => !window.IsVisible);

        Assert.Null(shell.Session);
    }

    [AvaloniaFact]
    public async Task Closing_OperationRunning_OwnerSaysNo_TheWindowStaysOpen_AndNothingIsCancelled()
    {
        await using var fixture = new SessionFixture();
        var tracker = new OperationTracker();
        var shell = fixture.CreateShell(tracker);
        var window = new MainWindow(shell, new CloseGuard(tracker, new FakeDialogs(answer: false)));
        window.Show();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        using var scope = tracker.Begin("clear faults");

        window.Close();
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.IsVisible);
        Assert.NotNull(shell.Session);
        Assert.False(scope.Token.IsCancellationRequested);
        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task Closing_OperationRunning_OwnerSaysYes_CancelsIt_ThenClosesAndReleasesTheSession()
    {
        await using var fixture = new SessionFixture();
        var tracker = new OperationTracker();
        var shell = fixture.CreateShell(tracker);
        var window = new MainWindow(shell, new CloseGuard(tracker, new FakeDialogs(answer: true)));
        window.Show();
        await shell.OnSessionOpenedAsync(await fixture.OpenDemoAsync());
        var scope = tracker.Begin("clear faults");
        var cancelled = false;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), scope.Token); // fails fast (no cancel within 5 s) instead of hanging the run
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            scope.Dispose();
        }, TestContext.Current.CancellationToken);

        window.Close();
        await WaitUntilAsync(() => !window.IsVisible);

        Assert.True(cancelled);
        Assert.Null(shell.Session);
    }
}
