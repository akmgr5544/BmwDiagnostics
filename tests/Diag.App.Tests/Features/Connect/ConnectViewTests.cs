using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Diag.App.Features.Connect;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Tests.Support;
using Diag.App.Theme;
using Diag.Knowledge.Loading;
using Diag.Services.Connection;
using Diag.Services.Storage;

namespace Diag.App.Tests.Features.Connect;

public class ConnectViewTests
{
    private static (Window Window, ConnectViewModel Vm, FakeCarFinder Finder) Show(string theme, string errorText = "The car did not answer in time.")
    {
        Application.Current!.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var finder = new FakeCarFinder();
        var opener = new FakeSessionOpener(new SessionOpener("unused", new EnetSessionFactory(), new KnowledgePackSource(), new CarStoreOpener(TimeProvider.System), TimeProvider.System))
        {
            RealThrows = new TimeoutException(errorText),
        };
        var vm = new ConnectViewModel(finder, new FakeAdapterDetector("USB 10/100 LAN"), opener);
        var window = new Window { Width = 1040, Height = 800, Content = new ConnectView { DataContext = vm } };
        window.Show();
        return (window, vm, finder);
    }

    private static List<string> Texts(Window window)
    {
        // Lists build their items at layout time; run the pending work so the screen shows what a person would see.
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Ready_ShowsTheTitleThreeStepsAndTheReadOnlyNote(string theme)
    {
        var (window, _, _) = Show(theme);
        var texts = Texts(window);

        Assert.Contains(Text.Get("Connect.Title"), texts);
        Assert.Contains(Text.Get("Connect.Step1.Title"), texts);
        Assert.Contains(Text.Get("Connect.Step2.Title"), texts);
        Assert.Contains(Text.Get("Connect.Step3.Title"), texts);
        Assert.Contains(Text.Get("Connect.ReadOnly"), texts);
        Assert.Contains(Text.Get("Connect.Network.Title"), texts);
        Assert.Contains("Cable detected · Ethernet adapter \"USB 10/100 LAN\"", texts);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task NoCar_ShowsTheThreeHints(string theme)
    {
        var (window, vm, _) = Show(theme);

        await vm.SearchCommand.ExecuteAsync(null);
        var texts = Texts(window);

        Assert.Contains(Text.Get("Connect.Hints.Title"), texts);
        Assert.Contains(Text.Get("Connect.Hint.Ignition"), texts);
        Assert.Contains(Text.Get("Connect.Hint.Cable"), texts);
        Assert.Contains(Text.Get("Connect.Hint.Usb"), texts);
    }

    [AvaloniaFact]
    public async Task Found_ShowsTheMaskedCarAndAConnectButton()
    {
        var (window, vm, finder) = Show("Light");
        finder.Cars = [Announcements.Car()];

        await vm.SearchCommand.ExecuteAsync(null);

        Assert.Contains("VIN WBA…0001 · gateway 169.254.12.7", Texts(window));
        Assert.DoesNotContain(Texts(window), t => t.Contains("WBA00000000000001"));
        var buttons = window.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).ToList();
        Assert.Contains(Text.Get("Connect.Connect"), buttons);
    }

    [AvaloniaFact]
    public void TheDemoCarLink_IsAlwaysThere()
    {
        var (window, _, _) = Show("Light");

        var buttons = window.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).ToList();

        Assert.Contains(Text.Get("Connect.Demo.Button"), buttons);
    }

    private static IEnumerable<Icon> Icons(Window window) =>
        window.GetVisualDescendants().OfType<Icon>().Where(i => i.IsEffectivelyVisible);

    private static Button ButtonWithText(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == text);

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    [AvaloniaFact]
    public void DoneStep_ShowsCheckIcon()
    {
        var (window, _, _) = Show("Light");
        Texts(window);

        Assert.Contains(Icons(window), i => i.Key == "Check");
        Assert.DoesNotContain(Texts(window), t => t.Contains('\u2713'));
    }

    [AvaloniaFact]
    public void NetworkCard_ShowsShieldIconAndReadOnlyCard_ShowsLockIcon()
    {
        var (window, _, _) = Show("Light");
        Texts(window);
        var icons = Icons(window).ToList();

        Assert.Contains(icons, i => i.Key != null && i.Key.StartsWith("Shield", StringComparison.Ordinal));
        Assert.Contains(icons, i => i.Key == "Lock");
    }

    [AvaloniaFact]
    public async Task SearchButtons_UseKitClasses()
    {
        var (window, vm, finder) = Show("Light");
        Texts(window);
        Assert.Contains("primary", ButtonWithText(window, Text.Get("Connect.Search")).Classes);
        Assert.Contains("secondary", ButtonWithText(window, Text.Get("Connect.Demo.Button")).Classes);

        finder.Cars = [Announcements.Car()];
        await vm.SearchCommand.ExecuteAsync(null);
        Texts(window);
        Assert.Contains("primary", ButtonWithText(window, Text.Get("Connect.Connect")).Classes);
        Assert.Contains("secondary", ButtonWithText(window, Text.Get("Connect.TryAgain")).Classes);

        var cancel = new TaskCompletionSource();
        finder.Gate = cancel;
        var search = vm.SearchCommand.ExecuteAsync(null);
        Texts(window);
        Assert.Contains("secondary", ButtonWithText(window, Text.Get("Connect.Cancel")).Classes);
        vm.CancelCommand.Execute(null);
        cancel.TrySetResult();
        await search;

        Texts(window);
        foreach (var b in window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string))
        {
            Assert.True(
                b.Classes.Contains("primary") || b.Classes.Contains("secondary") || b.Classes.Contains("quiet") || b.Classes.Contains("danger"),
                $"unclassed button: {b.Content}");
        }
    }

    [AvaloniaFact]
    public void StepsAndCards_UseSpaceScale()
    {
        var (window, _, _) = Show("Light");
        Texts(window);

        Assert.Equal(24, Named<StackPanel>(window, "HelpColumn").Spacing);
        Assert.Equal(12, Named<StackPanel>(window, "Step3Body").Spacing);
    }

    [AvaloniaFact]
    public async Task ConnectFailure_ShowsErrorAndTryAgainWithoutHintsCard()
    {
        var (window, vm, finder) = Show("Light");
        finder.Cars = [Announcements.Car()];
        await vm.SearchCommand.ExecuteAsync(null);
        await vm.ConnectCommand.ExecuteAsync(null); // the unused session path fails

        Assert.Equal(ConnectState.Failed, vm.State);
        var texts = Texts(window);
        Assert.Contains(vm.ErrorText!, texts);
        Assert.Contains(Text.Get("Connect.TryAgain"), window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content as string));
        Assert.DoesNotContain(Text.Get("Connect.Hints.Title"), texts);
        Assert.Contains(vm.ErrorDetail!, texts);
    }

    [AvaloniaFact]
    public void ErrorDetailLine_IsHiddenWhenEmpty()
    {
        var (window, vm, _) = Show("Light");
        Texts(window);

        var detail = Named<TextBlock>(window, "ErrorDetailText");

        Assert.True(string.IsNullOrEmpty(vm.ErrorDetail));
        Assert.False(detail.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void DemoCard_ShowsExplanationAndFullWidthSecondaryButton()
    {
        var (window, _, _) = Show("Light");
        var texts = Texts(window);

        Assert.Contains(Text.Get("Connect.Demo.Title"), texts);
        Assert.Contains(Text.Get("Connect.Demo.Body"), texts);
        var button = ButtonWithText(window, Text.Get("Connect.Demo.Button"));
        Assert.Contains("secondary", button.Classes);
        Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, button.HorizontalAlignment);
        Assert.Equal("Play", Button_IconKey(button));
    }

    private static string? Button_IconKey(Button b) => ButtonIcon.GetKey(b);

    [AvaloniaFact]
    public async Task ConnectView_AtMinWidth1000_LongErrorTextWraps()
    {
        var (window, vm, finder) = Show("Light", new string('x', 200));
        window.Width = 1000;
        finder.Cars = [Announcements.Car()];
        await vm.SearchCommand.ExecuteAsync(null);
        await vm.ConnectCommand.ExecuteAsync(null);
        Texts(window);
        window.UpdateLayout();

        var error = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && t.Text == vm.ErrorText);
        var card = error.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("card"));
        var errorBounds = error.TranslatePoint(default, card)!.Value;
        Assert.True(errorBounds.X + error.Bounds.Width <= card.Bounds.Width + 0.5);
        Assert.True(error.Bounds.Height > 20 * 1.5, "long text should wrap onto several lines");
    }
}
