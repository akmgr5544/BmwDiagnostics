using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using Diag.App.Features.HealthCheck;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Diag.App.Theme;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.App.Tests.Features.HealthCheck;

public class HealthCheckViewTests
{
    private sealed class NoNavigator : INavigator
    {
        public void Navigate(ObservableObject screen, string? selectedKey = null)
        {
        }

        public void Back()
        {
        }
    }

    private static async Task<(Window Window, HealthCheckViewModel Vm, SessionFixture Fixture)> ShowAsync(string theme = "Light", Action<HealthCheckViewModel>? arrange = null, double width = 1040)
    {
        Application.Current!.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var fixture = new SessionFixture();
        var session = await fixture.OpenDemoAsync();
        var vm = new HealthCheckViewModel(session, TimeProvider.System, new OperationTracker(), new NoNavigator());
        arrange?.Invoke(vm);
        var window = new Window { Width = width, Height = 800, Content = new HealthCheckView { DataContext = vm } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, vm, fixture);
    }

    private static void Refresh(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static FaultInfo Info(byte unit, uint code, Severity severity) =>
        new(unit, code, severity, LocalizedText.En($"Title {code:X}"), null, null, [], null, []);

    private static FoundFault Fault(byte unit, uint code, Severity? severity) =>
        new(new DtcRecord(code, DtcStatus.TestFailed), severity is { } s ? Info(unit, code, s) : null);

    private static ModuleResult Unit(byte address, ModuleStatus status, bool optional = false, params FoundFault[] faults) =>
        new(address, new KnownModule(address, LocalizedText.En($"Unit {address:X2}"), optional, []), status, faults, null);

    private static HealthReport Report(params ModuleResult[] modules) =>
        new(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(3), modules, CheckedEveryAddress: true);

    private static HealthReport Mixed() => Report(
        Unit(0x01, ModuleStatus.Ok),
        Unit(0x02, ModuleStatus.Ok),
        Unit(0x12, ModuleStatus.HasFaults, false, Fault(0x12, 0x1, Severity.Soon)),
        Unit(0x13, ModuleStatus.HasFaults, false, Fault(0x13, 0x2, Severity.Info)),
        Unit(0x14, ModuleStatus.HasFaults, false, Fault(0x14, 0x3, Severity.Stop)),
        Unit(0x15, ModuleStatus.HasFaults, false, Fault(0x15, 0x4, null)),
        Unit(0x20, ModuleStatus.NoReply, optional: true));

    private static List<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();

    private static Button? ButtonWith(Window window, string title) =>
        window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Content as string == title);

    private static IEnumerable<Border> Pills(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("pill") && b.IsEffectivelyVisible);

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Ready_ShowsRunButtonPrimaryWithPlayIcon(string theme)
    {
        var (window, _, fixture) = await ShowAsync(theme);
        await using var _ = fixture;

        var run = ButtonWith(window, Text.Get("Health.Run"));

        Assert.NotNull(run);
        Assert.Contains("primary", run.Classes);
        Assert.Equal("Play", ButtonIcon.GetKey(run));
        Assert.Contains(Text.Get("Health.Header.ReadyText"), Texts(window));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("pill") && b.IsEffectivelyVisible);
        Assert.Null(ButtonWith(window, Text.Get("Health.Save")));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Running_ShowsProgressAndCancel(string theme)
    {
        var (window, vm, fixture) = await ShowAsync(theme);
        await using var _ = fixture;
        // Drive the state the way a running scan does, without a car: progress is pushed by the scan's reporter.
        typeof(HealthCheckViewModel).GetProperty(nameof(HealthCheckViewModel.State))!.SetValue(vm, HealthCheckState.Running);
        typeof(HealthCheckViewModel).GetProperty(nameof(HealthCheckViewModel.Total))!.SetValue(vm, 34);
        typeof(HealthCheckViewModel).GetProperty(nameof(HealthCheckViewModel.Done))!.SetValue(vm, 11);
        Refresh(window);

        var bar = window.GetVisualDescendants().OfType<ProgressBar>().Single();
        Assert.Equal(1.0, bar.Maximum);
        Assert.Equal(11.0 / 34, bar.Value, 3);
        Assert.Contains("Checking address 12 of 34", Texts(window));
        var cancel = ButtonWith(window, Text.Get("Health.Cancel"));
        Assert.NotNull(cancel);
        Assert.Contains("secondary", cancel.Classes);
        Assert.Null(ButtonWith(window, Text.Get("Health.Run")));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Report_ShowsFourTilesAndRowsInOrder(string theme)
    {
        var (window, vm, fixture) = await ShowAsync(theme, v => v.ShowReport(Mixed()));
        await using var _ = fixture;
        var texts = Texts(window);

        foreach (var label in new[] { "Tile.Ok", "Tile.Problems", "Tile.Stop", "Tile.NoReply" })
        {
            Assert.Contains(Text.Get("Health." + label), texts);
        }

        var icons = window.GetVisualDescendants().OfType<Icon>().Select(i => i.Key).ToList();
        Assert.Contains("CircleCheck", icons);
        Assert.Contains("TriangleAlert", icons);
        Assert.Contains("OctagonAlert", icons);
        Assert.Contains("WifiOff", icons);

        // Stop, then the undescribed code, then Soon, then Info, then the silent unit: the order of the view model's rows.
        Assert.Equal(["Stop driving", "Not yet described", "Check soon", "For information", "No reply"], vm.Rows.Select(r => r.PillText));
        var positions = vm.Rows.Select(r => texts.IndexOf(r.Title)).ToList();
        Assert.All(positions, i => Assert.True(i >= 0));
        Assert.Equal(positions.OrderBy(i => i), positions);
        Assert.Equal(vm.Rows.Count, vm.Rows.Select(r => r.Title).Distinct().Count());
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Report_RowsUsePillClassesPerSeverity(string theme)
    {
        var (window, _, fixture) = await ShowAsync(theme, v => v.ShowReport(Mixed()));
        await using var _ = fixture;

        var pills = Pills(window).ToDictionary(p => ((TextBlock)p.Child!).Text!, p => p);

        Assert.Contains("stop", pills[Text.Get("Health.Pill.Stop")].Classes);
        Assert.Contains("warn", pills[Text.Get("Health.Pill.Soon")].Classes);
        Assert.Contains("info", pills[Text.Get("Health.Pill.Info")].Classes);
        foreach (var neutral in new[] { Text.Get("Health.Pill.Unknown"), Text.Get("Health.Pill.NoReply") })
        {
            var classes = pills[neutral].Classes;
            Assert.DoesNotContain("stop", classes);
            Assert.DoesNotContain("warn", classes);
            Assert.DoesNotContain("info", classes);
            Assert.DoesNotContain("ok", classes);
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Report_NoReplyRow_ShowsTryAgainQuietButton_AndFaultRowsHaveChevronInstead(string theme)
    {
        var (window, vm, fixture) = await ShowAsync(theme, v => v.ShowReport(Mixed()));
        await using var _ = fixture;

        var tryAgain = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == Text.Get("Health.TryAgain"));

        Assert.Contains("quiet", tryAgain.Classes);
        Assert.Same(vm.ReCheckCommand, tryAgain.Command);
        var chevrons = window.GetVisualDescendants().OfType<Icon>().Count(i => i.Key == "ChevronRight" && i.IsEffectivelyVisible);
        Assert.Equal(4, chevrons);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Report_ShowAll_ExpandsTheOkUnits(string theme)
    {
        var (window, vm, fixture) = await ShowAsync(theme, v => v.ShowReport(Mixed()));
        await using var _ = fixture;
        Assert.Contains("3 control units with no problems", Texts(window));
        Assert.DoesNotContain("Unit 01", Texts(window));

        var show = ButtonWith(window, Text.Get("Health.ShowAll"));
        Assert.NotNull(show);
        show.Command!.Execute(null);
        Refresh(window);

        Assert.True(vm.ShowAllOk);
        Assert.Contains("Unit 01", Texts(window));
        Assert.Contains("Unit 02", Texts(window));
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Report_With40Rows_Scrolls_AndDoesNotOverlapAt1000px(string theme)
    {
        var modules = Enumerable.Range(0, 40).Select(i => Unit((byte)(0x10 + i), ModuleStatus.HasFaults, false, Fault((byte)(0x10 + i), (uint)(0x100 + i), Severity.Soon))).ToArray();
        var (window, _, fixture) = await ShowAsync(theme, v => v.ShowReport(Report(modules)), width: 1000);
        await using var _ = fixture;

        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, $"extent {scroll.Extent.Height} viewport {scroll.Viewport.Height}");

        var rows = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("row") && b.IsEffectivelyVisible)
            .Select(b => new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size)).OrderBy(r => r.Y).ToList();
        Assert.Equal(40, rows.Count);
        for (var i = 1; i < rows.Count; i++)
        {
            Assert.True(rows[i].Y >= rows[i - 1].Bottom - 0.5, $"row {i} overlaps");
        }

        Assert.All(rows, r => Assert.True(r.Right <= window.Bounds.Width + 0.5));
    }

    [AvaloniaTheory]
    [InlineData(HealthCheckState.Cancelled)]
    [InlineData(HealthCheckState.Failed)]
    public async Task Cancelled_And_Failed_ShowRunAgain_AndNoReportParts(HealthCheckState state)
    {
        var (window, vm, fixture) = await ShowAsync("Light", v =>
        {
            v.ShowReport(Mixed()); // an earlier report must not leak into the stopped state
            typeof(HealthCheckViewModel).GetProperty(nameof(HealthCheckViewModel.State))!.SetValue(v, state);
        });
        await using var _ = fixture;

        var again = ButtonWith(window, Text.Get("Health.RunAgain"));

        Assert.NotNull(again);
        Assert.Contains("primary", again.Classes);
        Assert.Same(vm.RunCommand, again.Command);
        Assert.Empty(Pills(window));
        Assert.Null(ButtonWith(window, Text.Get("Health.Save")));
        Assert.DoesNotContain(Text.Get("Health.Tile.Ok"), Texts(window));
    }

    [AvaloniaFact]
    public async Task Header_ClearFaultCodesButtonIsDisabled_AndSaveIsSecondaryWithDownload()
    {
        var (window, _, fixture) = await ShowAsync("Light", v => v.ShowReport(Mixed()));
        await using var _ = fixture;

        var clear = ButtonWith(window, Text.Get("Health.Clear"));
        var save = ButtonWith(window, Text.Get("Health.Save"));

        Assert.NotNull(clear);
        Assert.False(clear.IsEffectivelyEnabled);
        Assert.Equal("Eraser", ButtonIcon.GetKey(clear));
        Assert.NotNull(save);
        Assert.Contains("secondary", save.Classes);
        Assert.Equal("Download", ButtonIcon.GetKey(save));
    }

    [AvaloniaFact]
    public async Task Header_DisabledClearButton_ShowsItsReasonAsVisibleText()
    {
        var (window, vm, fixture) = await ShowAsync("Light", v => v.ShowReport(Mixed()));
        await using var _ = fixture;

        Assert.Contains(Text.Get("Health.Clear.Note"), Texts(window));
        Assert.Equal(Text.Get("Health.Clear.Note"), vm.ClearFaultCodesNote);
    }

    [AvaloniaFact]
    public async Task Report_TileTextStaysInsideItsTile_AtNarrowWidth()
    {
        var (window, _, fixture) = await ShowAsync("Light", v => v.ShowReport(Mixed()), width: 1000);
        await using var _ = fixture;

        foreach (var label in new[] { "Tile.Ok", "Tile.Problems", "Tile.Stop", "Tile.NoReply" })
        {
            var block = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == Text.Get("Health." + label));
            var tile = block.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("card"));
            var right = block.TranslatePoint(new Point(block.Bounds.Width, 0), tile)!.Value.X;
            Assert.True(right <= tile.Bounds.Width, $"{label} text runs past its tile");
        }
    }
}
