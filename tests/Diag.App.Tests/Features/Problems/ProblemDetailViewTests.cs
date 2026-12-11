using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Diag.App.Features.Problems;
using Diag.App.Resources;
using Diag.App.Theme;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.App.Tests.Features.Problems;

public class ProblemDetailViewTests
{
    private static Window Show(ProblemDetailViewModel vm, string theme, double width = 1040)
    {
        Application.Current!.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new Window { Width = width, Height = 800, Content = new ProblemDetailView { DataContext = vm } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window;
    }

    private static ProblemDetailViewModel Vm(FoundFault fault, bool expert = false) =>
        ProblemDetailViewModelTests.Create(ProblemDetailViewModelTests.Unit(fault), fault, expert);

    private static List<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();

    private static Button? ButtonWith(Window window, string title) =>
        window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Content as string == title);

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void View_RendersAllSectionsLightAndDark(string theme)
    {
        var window = Show(Vm(ProblemDetailViewModelTests.Described()), theme);
        var texts = Texts(window);

        foreach (var key in new[] { "Problem.Serious", "Problem.Means", "Problem.Causes", "Problem.Advice", "Problem.Mechanic", "Problem.Code", "Problem.Unit", "Problem.Status" })
        {
            Assert.Contains(Text.Get(key), texts);
        }

        Assert.Contains("Exhaust gas sensor reading too low", texts);
        Assert.Contains("Reported by Engine (DDE) · code 12A4B1", texts);
        Assert.Contains("The sensor is old or dirty", texts);
        Assert.Contains("Active now", texts);
        Assert.Equal(3, texts.Count(t => t == "Not available yet"));
        Assert.DoesNotContain(Text.Get("Problem.Raw"), texts);
        var pill = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("pill") && b.IsEffectivelyVisible);
        Assert.Contains("warn", pill.Classes);
        Assert.NotNull(ButtonWith(window, Text.Get("Problem.Back")));
    }

    [AvaloniaFact]
    public void View_RawStatusRow_ShowsInExpertMode()
    {
        var window = Show(Vm(ProblemDetailViewModelTests.Described(), expert: true), "Light");

        Assert.Contains(Text.Get("Problem.Raw"), Texts(window));
        Assert.Contains("0x01", Texts(window));
    }

    [AvaloniaFact]
    public void View_TitleOnly_HidesSectionsThatAreEmpty()
    {
        var window = Show(Vm(ProblemDetailViewModelTests.TitleOnly()), "Light");
        var texts = Texts(window);

        Assert.Contains("Body computer message", texts);
        foreach (var key in new[] { "Problem.Serious", "Problem.Means", "Problem.Causes", "Problem.Advice" })
        {
            Assert.DoesNotContain(Text.Get(key), texts);
        }
    }

    [AvaloniaFact]
    public void View_UndescribedCode_ShowsOneSentenceAndNoSections()
    {
        var window = Show(Vm(ProblemDetailViewModelTests.Undescribed()), "Light");
        var texts = Texts(window);

        Assert.Equal(2, texts.Count(t => t == "Not yet described")); // pill and title
        Assert.Contains(Text.Get("Problem.Undescribed"), texts);
        foreach (var key in new[] { "Problem.Serious", "Problem.Means", "Problem.Causes", "Problem.Advice" })
        {
            Assert.DoesNotContain(Text.Get(key), texts);
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void View_CopyForMechanicIsSecondaryWithCopyIcon(string theme)
    {
        var window = Show(Vm(ProblemDetailViewModelTests.Described()), theme);

        var copy = ButtonWith(window, Text.Get("Problem.Copy"));

        Assert.NotNull(copy);
        Assert.Contains("secondary", copy.Classes);
        Assert.Equal("Copy", ButtonIcon.GetKey(copy));
        Assert.True(copy.IsEnabled);
    }

    [AvaloniaFact]
    public void View_ClearThisCodeIsDisabledWithItsNote()
    {
        var window = Show(Vm(ProblemDetailViewModelTests.Described()), "Light");

        var clear = ButtonWith(window, Text.Get("Problem.Clear"));

        Assert.NotNull(clear);
        Assert.False(clear.IsEffectivelyEnabled);
        Assert.Contains("primary", clear.Classes);
        Assert.Equal("Eraser", ButtonIcon.GetKey(clear));
        Assert.Contains("Arrives with the clear flow", Texts(window));
    }

    [AvaloniaFact]
    public void View_LongCausesAt1000px_Wrap()
    {
        var longCause = string.Join(' ', Enumerable.Repeat("a rather long explanation of one possible cause", 6));
        var fault = new FoundFault(new DtcRecord(0x1, DtcStatus.TestFailed),
            new FaultInfo(0x12, 1, Severity.Stop, LocalizedText.En("Title"), LocalizedText.En("Meaning"), LocalizedText.En("Serious"),
                [LocalizedText.En(longCause), LocalizedText.En(longCause)], LocalizedText.En("Advice"), []));
        var window = Show(Vm(fault), "Light", width: 1000);

        var block = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == longCause);

        Assert.True(block.Bounds.Height > 40, "the long cause wraps onto several lines");
        Assert.True(block.Bounds.Right <= window.Bounds.Width, "nothing runs off the right edge");
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1, "no horizontal scroll");
    }
}
