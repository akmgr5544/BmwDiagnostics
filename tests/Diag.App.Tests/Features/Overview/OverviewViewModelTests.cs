using Diag.App.Features.Overview;
using Diag.App.Features.Settings;
using Diag.App.Resources;
using Diag.App.Tests.Support;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Storage;

namespace Diag.App.Tests.Features.Overview;

public sealed class OverviewViewModelTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly SessionFixture _fixture = new(new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    private static async Task<OverviewViewModel> LoadAsync(Diag.App.Session.AppSession session, DistanceUnit units = DistanceUnit.Kilometres)
    {
        var vm = new OverviewViewModel(session, new FixedClock(Now), units);
        await vm.LoadAsync(CancellationToken.None);
        return vm;
    }

    [Fact]
    public async Task InfoOnlyLastCheck_IsNotCountedAsAProblem()
    {
        var session = await _fixture.OpenRealAsync();
        await session.Store.SaveLastCheckAsync(new LastCheck(Now, 4, 0, Verdict.InfoOnly), CancellationToken.None);

        var vm = await LoadAsync(session);

        Assert.Equal("Last check: today · only information messages", vm.LastCheckText);
        Assert.Equal("Only information messages", vm.ProblemsCardText);
    }

    [Fact]
    public async Task ProblemsCard_ShowsSecondLineWhenLastCheckExists()
    {
        var session = await _fixture.OpenRealAsync();
        await session.Store.SaveLastCheckAsync(new LastCheck(Now, 4, 1, Verdict.CheckSoon), CancellationToken.None);

        var vm = await LoadAsync(session);

        Assert.Equal("4 control units checked", vm.ProblemsDetailText);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 control unit checked")]
    [InlineData(2, "2 control units checked")]
    public async Task ProblemsCard_SecondLine_UsesSingularAndHidesZeroUnits(int units, string expected)
    {
        var session = await _fixture.OpenRealAsync();
        await session.Store.SaveLastCheckAsync(new LastCheck(Now, units, 0, Verdict.AllClear), CancellationToken.None);

        var vm = await LoadAsync(session);

        Assert.Equal(expected, vm.ProblemsDetailText);
    }

    [Fact]
    public async Task ProblemsCard_HidesSecondLineWhenNoCheck()
    {
        var vm = await LoadAsync(await _fixture.OpenRealAsync());

        Assert.Equal("", vm.ProblemsDetailText);
    }

    [Fact]
    public async Task Load_NoLastCheck_ShowsNoCheckYet()
    {
        var vm = await LoadAsync(await _fixture.OpenRealAsync());

        Assert.Equal(Text.Get("Overview.LastCheck.None"), vm.LastCheckText);
        Assert.Equal(Text.Get("Overview.LastCheck.None"), vm.ProblemsCardText);
    }

    [Fact]
    public async Task Load_LastCheck12DaysAgo_ShowsRelativeTimeAndCount()
    {
        var vm = await LoadAsync(await _fixture.OpenDemoAsync()); // the demo is seeded: 12 days ago, 2 problems

        Assert.Equal("Last check: 12 days ago · 2 problems found", vm.LastCheckText);
        Assert.Equal("2 need attention", vm.ProblemsCardText);
    }

    [Theory]
    [InlineData(0, 1, Verdict.CheckSoon, "Last check: today · 1 problem found", "1 needs attention")]
    [InlineData(1, 1, Verdict.CheckSoon, "Last check: yesterday · 1 problem found", "1 needs attention")]
    [InlineData(3, 0, Verdict.AllClear, "Last check: 3 days ago · no problems found", "No problems found")]
    // An incomplete check with no faults must never read as "no problems found" (design: no false all-clear).
    [InlineData(5, 0, Verdict.Incomplete, "Last check: 5 days ago · not every control unit was checked", "Not every control unit was checked")]
    public async Task Load_LastCheckWording(int daysAgo, int faults, Verdict verdict, string lastCheck, string card)
    {
        var session = await _fixture.OpenRealAsync();
        await session.Store.SaveLastCheckAsync(new LastCheck(Now.AddDays(-daysAgo), 4, faults, verdict), CancellationToken.None);

        var vm = await LoadAsync(session);

        Assert.Equal(lastCheck, vm.LastCheckText);
        Assert.Equal(card, vm.ProblemsCardText);
    }

    [Fact]
    public async Task RealSession_BatteryAndNextService_AreNotAvailable_NoNumbers()
    {
        var vm = await LoadAsync(await _fixture.OpenRealAsync());

        Assert.Equal(Text.Get("Overview.NotAvailable"), vm.BatteryText);
        Assert.Equal(Text.Get("Overview.NotAvailable"), vm.NextServiceText);
        Assert.DoesNotContain(vm.BatteryText + vm.NextServiceText, char.IsDigit);
        Assert.False(vm.IsDemo);
    }

    [Fact]
    public async Task DemoSession_ShowsLabelledDemoValues()
    {
        var vm = await LoadAsync(await _fixture.OpenDemoAsync());

        Assert.True(vm.IsDemo);
        Assert.Equal("12.6 V · demo value", vm.BatteryText);
        Assert.Equal("Test item A: 1500 km, 60 days left · demo value", vm.NextServiceText);
    }

    [Fact]
    public async Task DemoSession_LoadingTwice_ShowsTheSameServiceValues_AndLeavesTheBeforeReadingForTheReset()
    {
        // The guided reset reads the service values "before" and "after". Showing them on the Overview must not use up the
        // demo's "before" reading, or a reset that never happened would appear done.
        var session = await _fixture.OpenDemoAsync();
        var vm = await LoadAsync(session);
        await vm.LoadAsync(CancellationToken.None);

        Assert.Equal("Test item A: 1500 km, 60 days left · demo value", vm.NextServiceText);
        var before = await session.Cbs.ReadAsync(CancellationToken.None);
        Assert.Equal(1500, before![0].RemainingKm);
    }

    [Fact]
    public async Task DemoSession_Miles_ConvertsDistances()
    {
        var vm = await LoadAsync(await _fixture.OpenDemoAsync(), DistanceUnit.Miles);

        Assert.Equal("Test item A: 932 mi, 60 days left · demo value", vm.NextServiceText); // 1500 km / 1.609344
    }

    [Fact]
    public async Task Header_ShowsTheMaskedVinOnly_AndDemoSaysDemo()
    {
        var real = await LoadAsync(await _fixture.OpenRealAsync());
        var demo = await LoadAsync(await _fixture.OpenDemoAsync());

        Assert.Equal("VIN WBA…0001 · gateway 127.0.0.1", real.HeaderText);
        Assert.DoesNotContain(SessionFixture.CarVin, real.HeaderText + real.HeaderTitle + real.LastCheckText + real.ProblemsCardText);
        Assert.Equal(Text.Get("Overview.DemoCar"), demo.HeaderTitle);
    }

    [Fact]
    public async Task QuickActions_OnlyRunHealthCheckIsOn_AndTheOthersSayWhy()
    {
        var vm = await LoadAsync(await _fixture.OpenDemoAsync());
        vm.AttachRunHealthCheck(() => Task.CompletedTask);

        Assert.True(vm.RunHealthCheckCommand.CanExecute(null));
        Assert.Equal(Text.Get("Overview.RunCheck"), vm.RunHealthCheckTitle);
        Assert.All(new[] { vm.ClearFaultCodes, vm.ResetServiceReminder, vm.RegisterBattery }, a => Assert.False(a.IsEnabled));
        Assert.Equal(Text.Get("Overview.NotYet"), vm.ClearFaultCodes.Note);
        Assert.Equal(Text.Get("Overview.NotYet"), vm.ResetServiceReminder.Note);
        Assert.Equal(Text.Get("Overview.ComingLater"), vm.RegisterBattery.Note);
    }

    [Fact]
    public async Task RunHealthCheck_IsOffUntilTheShellAttachesIt_ThenRunsIt()
    {
        var vm = await LoadAsync(await _fixture.OpenDemoAsync());
        Assert.False(vm.RunHealthCheckCommand.CanExecute(null));

        var runs = 0;
        vm.AttachRunHealthCheck(() =>
        {
            runs++;
            return Task.CompletedTask;
        });
        await vm.RunHealthCheckCommand.ExecuteAsync(null);

        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task Load_StoreFailure_ShowsNotAvailable_NoCrash()
    {
        var session = await _fixture.OpenRealAsync();
        await session.Store.DisposeAsync(); // the car file is gone from under the screen

        var vm = await LoadAsync(session);

        Assert.Equal(Text.Get("Overview.LastCheck.Unavailable"), vm.LastCheckText);
    }
}
