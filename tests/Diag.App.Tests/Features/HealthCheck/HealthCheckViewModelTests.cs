using CommunityToolkit.Mvvm.ComponentModel;
using Diag.App.Features.HealthCheck;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Storage;

namespace Diag.App.Tests.Features.HealthCheck;

public sealed class HealthCheckViewModelTests : IAsyncDisposable
{
    private readonly SessionFixture _fixture = new();
    private readonly OperationTracker _tracker = new();
    private readonly FakeNavigator _navigator = new();

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    private sealed class FakeNavigator : INavigator
    {
        public List<(ObservableObject Screen, string? Key)> Navigated { get; } = [];

        public void Navigate(ObservableObject screen, string? selectedKey = null) => Navigated.Add((screen, selectedKey));

        public void Back()
        {
        }
    }

    private HealthCheckViewModel Create(AppSession session) => new(session, TimeProvider.System, _tracker, _navigator);

    private async Task<(AppSession Session, HealthCheckViewModel Vm)> DemoAsync()
    {
        var session = await _fixture.OpenDemoAsync();
        return (session, Create(session));
    }

    private static IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>> Dtcs(byte unit, params DtcRecord[] records) =>
        new Dictionary<byte, IReadOnlyList<DtcRecord>> { [unit] = records };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out waiting");
            await Task.Delay(5);
        }
    }

    private static async Task<LastCheck?> ReadLastCheckAsync(AppSession session)
    {
        await using var store = await new CarStoreOpener(TimeProvider.System).OpenAsync(session.DataFolder, session.Vin, CancellationToken.None);
        return await store.ReadLastCheckAsync(CancellationToken.None);
    }

    [Fact]
    public async Task NewViewModel_IsReady_WithNoReportAndNothingRunning()
    {
        var (_, vm) = await DemoAsync();

        Assert.Equal(HealthCheckState.Ready, vm.State);
        Assert.Null(vm.LastReport);
        Assert.Empty(vm.Rows);
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.False(vm.ExportCommand.CanExecute(null));
        Assert.False(vm.ClearFaultCodesCommand.CanExecute(null));
        Assert.False(_tracker.IsBusy);
    }

    [Fact]
    public async Task Run_OnDemoCar_ProducesTheFourUnitReport()
    {
        var (_, vm) = await DemoAsync();
        var completed = 0;
        vm.ReportCompleted += (_, _) => completed++;

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Report, vm.State);
        Assert.NotNull(vm.LastReport);
        Assert.Equal(1, completed);
        Assert.Equal("1 problem needs attention", vm.HeaderTitle);
        Assert.Contains("Checked 4 control units", vm.HeaderSubtitle);
        Assert.Contains("Get it checked soon.", vm.HeaderSubtitle);
        Assert.Contains("Also 1 information message.", vm.HeaderSubtitle);
        Assert.Equal(2, vm.UnitsOk); // the gateway, and the body computer with its information-only message
        Assert.Equal(1, vm.WithProblems);
        Assert.False(vm.HasSilent);
        Assert.Equal(0, vm.StopDriving);
        Assert.Equal(1, vm.NoReply);
        Assert.Equal(["Check soon", "For information", "No reply"], vm.Rows.Select(r => r.PillText));
        Assert.Equal([true, true, false], vm.Rows.Select(r => r.IsFault));
        Assert.Equal([false, false, true], vm.Rows.Select(r => r.IsNoReply));
        Assert.Equal(Text.Get("Health.NoReply.Optional"), vm.Rows[2].Subtitle);
        Assert.Contains("12A4B1", vm.Rows[0].Subtitle);
        Assert.Contains(Text.Get("Health.State.Active"), vm.Rows[0].Subtitle);
        Assert.NotEmpty(vm.TimeText);
        Assert.NotEmpty(vm.OkUnits);
        Assert.False(_tracker.IsBusy);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task Run_SavesTheLastCheckRecord()
    {
        var (session, vm) = await DemoAsync();

        await vm.RunAsync();

        var saved = await session.Store.ReadLastCheckAsync(CancellationToken.None);
        Assert.NotNull(saved);
        Assert.Equal(4, saved.Units);
        Assert.Equal(1, saved.Faults); // information-only codes are not problems
        Assert.Equal(Verdict.CheckSoon, saved.Verdict);
        Assert.Equal(vm.LastReport!.StartedAt, saved.At);
    }

    [Fact]
    public async Task Run_ReportsProgress_UpToTheTotal()
    {
        var (_, vm) = await DemoAsync();
        var seen = new List<(int Done, int Total, double Progress)>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HealthCheckViewModel.Done))
            {
                seen.Add((vm.Done, vm.Total, vm.Progress));
            }
        };

        await vm.RunAsync();

        Assert.NotEmpty(seen);
        Assert.Equal(seen.Select(s => s.Done).Order(), seen.Select(s => s.Done));
        Assert.All(seen, s => Assert.InRange(s.Progress, 0.0, 1.0));
        Assert.True(vm.Total > 4);
        Assert.Equal(vm.Total, vm.Done);
        Assert.Equal(1.0, vm.Progress);
    }

    [Fact]
    public async Task Run_Cancelled_ShowsNoReportAndWritesNoLastCheck()
    {
        var (session, vm) = await DemoAsync();
        var before = await session.Store.ReadLastCheckAsync(CancellationToken.None); // the demo's made-up "12 days ago" record
        var completed = 0;
        vm.ReportCompleted += (_, _) => completed++;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HealthCheckViewModel.Done) && vm.Done == 1)
            {
                vm.CancelCommand.Execute(null);
            }
        };

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Cancelled, vm.State);
        Assert.Null(vm.LastReport);
        Assert.Empty(vm.Rows);
        Assert.Equal(0, completed);
        Assert.Equal(Text.Get("Health.Header.Cancelled"), vm.HeaderTitle);
        Assert.Equal(before, await session.Store.ReadLastCheckAsync(CancellationToken.None));
        Assert.False(_tracker.IsBusy);
        Assert.True(vm.RunCommand.CanExecute(null));
        Assert.False(vm.CancelCommand.CanExecute(null));
    }

    [Fact]
    public async Task Run_CancelledByTheTracker_LikeClosingTheWindow_IsCancelledToo()
    {
        var (_, vm) = await DemoAsync();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HealthCheckViewModel.Done) && vm.Done == 1)
            {
                Assert.Equal(CloseGuard.HealthCheckOperation, _tracker.CurrentDescription);
                _tracker.CancelAll();
            }
        };

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Cancelled, vm.State);
        Assert.Null(vm.LastReport);
    }

    [Fact]
    public async Task Run_AfterACancelledRun_CanRunAgain_AndKeepsNothingFromTheCancelledOne()
    {
        var (_, vm) = await DemoAsync();
        var cancelled = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (!cancelled && e.PropertyName == nameof(HealthCheckViewModel.Done) && vm.Done == 1)
            {
                cancelled = true;
                vm.CancelCommand.Execute(null);
            }
        };
        await vm.RunAsync();
        Assert.Equal(HealthCheckState.Cancelled, vm.State);

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Report, vm.State);
        Assert.Equal(3, vm.Rows.Count);
    }

    [Fact]
    public async Task Run_Failure_ShowsFailedWithSafeWording_AndWritesNothing()
    {
        var session = await _fixture.OpenRealAsync();
        var vm = Create(session);
        await _fixture.StopGatewayAsync(); // the car is switched off while the cable stays connected

        await vm.RunAsync();

        Assert.NotEqual(HealthCheckState.Report, vm.State);
        Assert.Equal(HealthCheckState.Failed, vm.State);
        Assert.Null(vm.LastReport);
        Assert.Empty(vm.Rows);
        Assert.Equal(Text.Get("Health.Header.Failed"), vm.HeaderTitle);
        Assert.Contains("not changed", vm.HeaderSubtitle); // the car is fine because a scan only reads
        Assert.DoesNotContain("Exception", vm.HeaderSubtitle);
        Assert.False(_tracker.IsBusy);
        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task Run_WhileRunning_IsRejected()
    {
        var (_, vm) = await DemoAsync();
        Task? second = null;
        var started = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HealthCheckViewModel.State) && vm.State == HealthCheckState.Running)
            {
                started++;
            }

            if (e.PropertyName == nameof(HealthCheckViewModel.Done) && vm.Done == 1 && second is null)
            {
                Assert.False(vm.RunCommand.CanExecute(null));
                second = vm.RunAsync();
            }
        };

        await vm.RunAsync();

        Assert.NotNull(second);
        await second;
        Assert.Equal(1, started);
        Assert.Equal(HealthCheckState.Report, vm.State);
    }

    [Fact]
    public async Task Run_AfterDisconnect_DoesNotWriteToTheStore_AndShowsNoReport()
    {
        // Unit 0xE5 acknowledges and never answers: the scan stalls there for a second, long enough to close the session.
        var session = await _fixture.OpenRealAsync(silentUnits: new HashSet<byte> { 0xE5 });
        var vm = Create(session);
        var completed = 0;
        vm.ReportCompleted += (_, _) => completed++;

        var run = vm.RunAsync();
        await WaitUntilAsync(() => vm.Total > 0 && vm.Done >= vm.Total - 20);
        await session.DisposeAsync(); // the car was disconnected mid-scan
        await run;

        Assert.NotEqual(HealthCheckState.Report, vm.State);
        Assert.Null(vm.LastReport);
        Assert.Equal(0, completed);
        Assert.False(_tracker.IsBusy);
        Assert.Null(await ReadLastCheckAsync(session));
    }

    private static FaultInfo Info(byte unit, uint code, Severity severity) =>
        new(unit, code, severity, LocalizedText.En($"Title {code:X}"), null, null, [], null, []);

    private static FoundFault Fault(byte unit, uint code, Severity? severity, bool active = true) =>
        new(new DtcRecord(code, active ? DtcStatus.TestFailed : DtcStatus.Confirmed), severity is { } s ? Info(unit, code, s) : null);

    private static ModuleResult Unit(byte address, ModuleStatus status, bool optional = false, params FoundFault[] faults) =>
        new(address, new KnownModule(address, LocalizedText.En($"Unit {address:X2}"), optional, []), status, faults, status == ModuleStatus.CouldNotRead ? "refused" : null);

    private static HealthReport Report(bool everyAddress, params ModuleResult[] modules) =>
        new(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(3), modules, CheckedEveryAddress: everyAddress);

    private async Task<HealthCheckViewModel> ShownAsync(HealthReport report)
    {
        var (_, vm) = await DemoAsync();
        vm.ShowReport(report);
        return vm;
    }

    [Fact]
    public async Task Rows_AreOrderedBySeverityThenNoReply()
    {
        var vm = await ShownAsync(Report(
            everyAddress: true,
            Unit(0x01, ModuleStatus.NoReply),
            Unit(0x02, ModuleStatus.HasFaults, false, Fault(0x02, 0x1, Severity.Info), Fault(0x02, 0x2, Severity.Soon)),
            Unit(0x03, ModuleStatus.HasFaults, false, Fault(0x03, 0x3, null), Fault(0x03, 0x4, Severity.Stop)),
            Unit(0x04, ModuleStatus.CouldNotRead),
            Unit(0x05, ModuleStatus.NoReply, optional: true)));

        Assert.Equal(
            ["Stop driving", "Not yet described", "Check soon", "For information", "No reply", "No reply", "Couldn't read"],
            vm.Rows.Select(r => r.PillText));
        Assert.Equal([true, true, true, true, false, false, false], vm.Rows.Select(r => r.IsFault));
        Assert.Equal([0x03, 0x03, 0x02, 0x02, 0x01, 0x05, 0x04], vm.Rows.Select(r => (int)r.Module.Address));
        Assert.Equal(1, vm.StopDriving);
        Assert.Equal(3, vm.NoReply); // two that didn't reply and one that couldn't be read
        Assert.Equal(2, vm.WithProblems);
        Assert.Equal(Text.Get("Health.NoReply.Required"), vm.Rows[4].Subtitle);
        Assert.Equal(Text.Get("Health.NoReply.Optional"), vm.Rows[5].Subtitle);
        Assert.Equal("refused", vm.Rows[6].Subtitle);
    }

    [Fact]
    public async Task Header_WithNoFaultsAndEveryAddressChecked_SaysNoProblems_OnlyWhenTheVerdictIsAllClear()
    {
        var vm = await ShownAsync(Report(true, Unit(0x01, ModuleStatus.Ok), Unit(0x02, ModuleStatus.Ok)));

        Assert.Equal(Verdict.AllClear, vm.LastReport!.Verdict);
        Assert.Equal("No problems found", vm.HeaderTitle);
        Assert.Equal(2, vm.UnitsOk);
        Assert.Equal(["Unit 01", "Unit 02"], vm.OkUnits);
        Assert.Empty(vm.Rows);
    }

    [Fact]
    public async Task Header_PackUnitsOnlyChecked_NeverSaysNoProblems()
    {
        var vm = await ShownAsync(Report(false, Unit(0x01, ModuleStatus.Ok)));

        Assert.Equal(Verdict.Incomplete, vm.LastReport!.Verdict);
        Assert.Equal(Text.Get("Health.Header.Incomplete"), vm.HeaderTitle);
        Assert.NotEqual("No problems found", vm.HeaderTitle);
    }

    [Fact]
    public async Task Header_Incomplete_NeverSaysNoProblemsFound()
    {
        var vm = await ShownAsync(Report(true, Unit(0x01, ModuleStatus.Ok), Unit(0x02, ModuleStatus.NoReply)));

        Assert.Equal(Verdict.Incomplete, vm.LastReport!.Verdict);
        Assert.Equal(Text.Get("Health.Header.Incomplete"), vm.HeaderTitle);
        Assert.Contains(Text.Get("Health.Verdict.Incomplete"), vm.HeaderSubtitle);
        Assert.DoesNotContain("No problems found", vm.HeaderSubtitle);
        Assert.Equal(1, vm.NoReply);
    }

    [Fact]
    public async Task Header_InfoOnly_SaysOnlyInformation()
    {
        var vm = await ShownAsync(Report(true, Unit(0x01, ModuleStatus.HasFaults, false, Fault(0x01, 0x1, Severity.Info, active: false))));

        Assert.Equal(Verdict.InfoOnly, vm.LastReport!.Verdict);
        Assert.Equal(Text.Get("Health.Header.InfoOnly"), vm.HeaderTitle);
        Assert.Contains(Text.Get("Health.State.Stored"), vm.Rows[0].Subtitle);
        Assert.Equal(0, vm.WithProblems);
        Assert.Equal(1, vm.UnitsOk);
        Assert.DoesNotContain("problem", vm.HeaderTitle);
    }

    [Fact]
    public async Task Header_OneProblem_UsesTheSingularWording()
    {
        var vm = await ShownAsync(Report(true, Unit(0x01, ModuleStatus.HasFaults, false, Fault(0x01, 0x1, Severity.Stop))));

        Assert.Equal("1 problem needs attention", vm.HeaderTitle);
    }

    [Fact]
    public async Task Report_WithUndescribedCode_ShowsNotYetDescribedAndNeverAllClear()
    {
        var session = await _fixture.OpenRealAsync(Dtcs(0x77, new DtcRecord(0xABCDEF, DtcStatus.TestFailed)));
        var vm = Create(session);

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Report, vm.State);
        var row = Assert.Single(vm.Rows, r => r.IsFault);
        Assert.Equal("Not yet described", row.PillText);
        Assert.Equal("Not yet described", row.Title);
        Assert.Equal(Severity.Unknown, row.Severity);
        Assert.Contains("ABCDEF", row.Subtitle);
        Assert.Equal(Verdict.Unknown, vm.LastReport!.Verdict);
        Assert.Equal("1 problem needs attention", vm.HeaderTitle);
        Assert.DoesNotContain("No problems found", vm.HeaderTitle);
        Assert.DoesNotContain("No problems found.", vm.HeaderSubtitle);
    }

    [Fact]
    public async Task OpenProblem_NavigatesToTheDetail_UnderProblems()
    {
        var (session, vm) = await DemoAsync();
        await vm.RunAsync();
        var row = vm.Rows.First(r => r.IsFault);

        vm.OpenProblemCommand.Execute(row);

        var navigated = Assert.Single(_navigator.Navigated);
        var detail = Assert.IsType<Diag.App.Features.Problems.ProblemDetailViewModel>(navigated.Screen);
        Assert.Equal("problems", navigated.Key);
        Assert.Equal(row.Title, detail.Title);
        Assert.Equal(HealthCheckState.Report, vm.State);
        Assert.DoesNotContain(session.Vin, detail.ReportedBy);
    }

    [Fact]
    public async Task OpenProblem_IgnoresAUnitRow()
    {
        var (_, vm) = await DemoAsync();
        vm.ShowReport(new HealthReport(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(1),
            [new ModuleResult(0x20, null, ModuleStatus.NoReply, [], null)], true));

        vm.OpenProblemCommand.Execute(vm.Rows[0]);

        Assert.Empty(_navigator.Navigated);
    }

    [Fact]
    public async Task Header_TwoInfoAndOneSoon_CountsOnlyTheProblem()
    {
        var vm = await ShownAsync(Report(true, Unit(0x01, ModuleStatus.HasFaults, false,
            Fault(0x01, 0x1, Severity.Info), Fault(0x01, 0x2, Severity.Info), Fault(0x01, 0x3, Severity.Soon))));

        Assert.Equal("1 problem needs attention", vm.HeaderTitle);
        Assert.Contains("Also 2 information messages.", vm.HeaderSubtitle);
    }

    [Fact]
    public async Task Progress_TextSaysAddress()
    {
        var (_, vm) = await DemoAsync();
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HealthCheckViewModel.Done))
            {
                texts.Add(vm.ProgressText);
            }
        };

        await vm.RunAsync();

        Assert.Contains(texts, t => t.StartsWith("Checking address "));
        Assert.DoesNotContain(texts, t => t.Contains("unit"));
    }

    [Fact]
    public async Task Run_GatewayOnlyAnswers_NothingSaysNoProblemsFound_AndStoresIncomplete()
    {
        // A real car whose pack names only the gateway: every other address is acknowledged and then silent.
        var silent = Enumerable.Range(0x01, 0x0A).Select(i => (byte)i).Where(a => a != 0x10).ToHashSet();
        var session = await _fixture.OpenRealAsync(silentUnits: silent);
        var vm = Create(session);

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Report, vm.State);
        var report = vm.LastReport!;
        Assert.True(report.SilentAddresses.Count > 0);
        Assert.True(report.Present.Count() <= 1);
        Assert.Equal(Text.Get("Health.Header.Incomplete"), vm.HeaderTitle);
        Assert.DoesNotContain("No problems found", vm.HeaderTitle);
        Assert.DoesNotContain("No problems found", vm.HeaderSubtitle);
        Assert.True(vm.HasSilent);
        Assert.Contains("didn't answer", vm.SilentText);
        var saved = HealthReportTextForSave(vm, session);
        Assert.DoesNotContain("No problems found", await saved);
        Assert.Equal(Verdict.Incomplete, (await session.Store.ReadLastCheckAsync(CancellationToken.None))!.Verdict);
        var overview = new Diag.App.Features.Overview.OverviewViewModel(session, TimeProvider.System, Diag.App.Features.Settings.DistanceUnit.Kilometres);
        await overview.LoadAsync(CancellationToken.None);
        Assert.DoesNotContain("No problems", overview.LastCheckText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("No problems", overview.ProblemsCardText, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> HealthReportTextForSave(HealthCheckViewModel vm, AppSession session)
    {
        var saver = new FakeFileSaver();
        var withSaver = new HealthCheckViewModel(session, TimeProvider.System, new OperationTracker(), new FakeNavigator(), fileSaver: saver);
        withSaver.ShowReport(vm.LastReport!);
        await withSaver.ExportCommand.ExecuteAsync(null);
        return saver.Text ?? "";
    }

    [Fact]
    public async Task Run_ReportShown_RaisesBeforeReportCompleted_AndBeforeTheSaveEnds()
    {
        var (_, vm) = await DemoAsync();
        var order = new List<string>();
        vm.ReportShown += (_, _) => order.Add("shown:" + vm.State);
        vm.ReportCompleted += (_, _) => order.Add("completed");

        await vm.RunAsync();

        Assert.Equal(["shown:Report", "completed"], order);
    }

    [Fact]
    public async Task Run_ThrowingSubscriber_DoesNotTurnTheReportIntoFailed()
    {
        var (_, vm) = await DemoAsync();
        vm.ReportCompleted += (_, _) => throw new InvalidOperationException("subscriber bug");
        vm.ReportShown += (_, _) => throw new InvalidOperationException("subscriber bug");

        await vm.RunAsync();

        Assert.Equal(HealthCheckState.Report, vm.State);
        Assert.NotNull(vm.LastReport);
    }

    [Fact]
    public async Task Report_FileNameAndTime_UseTheInvariantCulture()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
        try
        {
            var (session, _) = await DemoAsync();
            var saver = new FakeFileSaver();
            var vm = new HealthCheckViewModel(session, TimeProvider.System, _tracker, _navigator, fileSaver: saver);
            vm.ShowReport(Report(true, Unit(0x01, ModuleStatus.Ok)));

            await vm.ExportCommand.ExecuteAsync(null);

            Assert.Matches(@"^DriveCheck report 20\d\d-\d\d-\d\d \d{4}\.txt$", saver.Name);
            Assert.Matches(@"20\d\d-\d\d-\d\d \d\d:\d\d", vm.TimeText);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = old;
        }
    }

    private static HealthReport WithSilent(HealthReport r, params byte[] silent) => r with { SilentAddresses = silent };

    [Fact]
    public async Task GatewayOnlyWithAnInfoCodeAndSilentAddresses_IsIncomplete_NeverNothingNeedsFixing()
    {
        var report = WithSilent(Report(true, Unit(0x10, ModuleStatus.HasFaults, false, Fault(0x10, 0x1, Severity.Info))), 0x12, 0x13);
        Assert.Equal(Verdict.InfoOnly, report.Verdict); // the engine alone would reassure
        Assert.Equal(Verdict.Incomplete, ReportAssessment.Effective(report));
        var (session, _) = await DemoAsync();
        var saver = new FakeFileSaver();
        var vm = new HealthCheckViewModel(session, TimeProvider.System, _tracker, _navigator, fileSaver: saver);

        vm.ShowReport(report);
        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(Text.Get("Health.Header.Incomplete"), vm.HeaderTitle);
        Assert.Contains(Text.Get("Health.Verdict.RestNotChecked"), vm.HeaderSubtitle);
        foreach (var text in new[] { vm.HeaderTitle, vm.HeaderSubtitle, saver.Text! })
        {
            Assert.DoesNotContain("Nothing needs fixing", text);
            Assert.DoesNotContain("No problems found", text);
            Assert.DoesNotContain("Only information messages", text);
        }
    }

    [Fact]
    public async Task NobodyAnswered_WithSilentAddresses_IsIncomplete()
    {
        var report = WithSilent(Report(true), 0x12);

        Assert.Equal(Verdict.AllClear, report.Verdict);
        Assert.Equal(Verdict.Incomplete, ReportAssessment.Effective(report));
    }

    [Fact]
    public async Task GatewayOkWithOptionalNoReplyUnitsAndSilentAddresses_IsNotNoProblemsFound()
    {
        var vm = await ShownAsync(WithSilent(Report(true,
            Unit(0x10, ModuleStatus.Ok), Unit(0x20, ModuleStatus.NoReply, optional: true), Unit(0x21, ModuleStatus.NoReply, optional: true)), 0x12));

        Assert.Equal(Text.Get("Health.Header.Incomplete"), vm.HeaderTitle);
        Assert.DoesNotContain("No problems found", vm.HeaderSubtitle);
    }
}
