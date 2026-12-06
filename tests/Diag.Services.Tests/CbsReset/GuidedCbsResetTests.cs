using Diag.Protocols.Uds;
using Diag.Services.Actions;
using Diag.Services.CbsReset;
using Diag.Services.Providers;
using Diag.Services.Safety;
using Diag.Services.SessionLog;
using Diag.Services.Tests.Support;

namespace Diag.Services.Tests.CbsReset;

public class GuidedCbsResetTests
{
    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    private static readonly IReadOnlyList<CbsItem> Before = [new CbsItem("Test item A", 1500, 60), new CbsItem("Test item B", 9000, 300)];
    private static readonly IReadOnlyList<CbsItem> AfterReset = [new CbsItem("Test item A", 30000, 730), new CbsItem("Test item B", 9000, 300)];

    /// <summary>Returns the queued readings one by one: the first read is "before", the second "after".</summary>
    private sealed class FakeCbsSource(params IReadOnlyList<CbsItem>?[] reads) : ICbsSource
    {
        private readonly Queue<IReadOnlyList<CbsItem>?> _reads = new(reads);

        public int ReadCount { get; private set; }

        public ValueTask<IReadOnlyList<CbsItem>?> ReadAsync(CancellationToken ct)
        {
            ReadCount++;
            return ValueTask.FromResult(_reads.Count > 0 ? _reads.Dequeue() : null);
        }
    }

    private static async Task<(RunResult<CbsResetReport> Result, FakePrompt Prompt, FakeSessionLog Log)> RunAsync(
        ICbsSource source, double volts = 12.6, FakePrompt? prompt = null, IReadOnlyList<string>? steps = null)
    {
        prompt ??= new FakePrompt();
        var log = new FakeSessionLog();
        var readings = new FixedReadings(volts, IgnitionState.OnEngineOff);
        var runner = new GuardedActionRunner(
            new UdsClient(new NullTransport()),
            new SafetyGuard(readings, readings),
            new SafetyLimits(),
            prompt,
            log,
            TimeProvider.System);
        var result = await runner.RunAsync(new GuidedCbsResetAction(source, steps), Ct());
        return (result, prompt, log);
    }

    [Fact]
    public async Task Reset_ValuesIncrease_Confirmed()
    {
        var (result, _, _) = await RunAsync(new FakeCbsSource(Before, AfterReset));

        Assert.Equal(RunStatus.Completed, result.Status);
        var report = result.Value!;
        Assert.Equal(CbsOutcome.ResetConfirmed, report.Outcome);
        Assert.Equal(Before, report.Before);
        Assert.Equal(AfterReset, report.After);
    }

    [Fact]
    public async Task Reset_ValuesUnchanged_NotChanged()
    {
        var (result, _, _) = await RunAsync(new FakeCbsSource(Before, Before));

        Assert.Equal(CbsOutcome.NotChanged, result.Value!.Outcome);
    }

    [Fact]
    public async Task Reset_OnlyItemsPresentBothTimesCount()
    {
        IReadOnlyList<CbsItem> renamed = [new CbsItem("Some other item", 99999, 999)];

        var (result, _, _) = await RunAsync(new FakeCbsSource(Before, renamed));

        Assert.Equal(CbsOutcome.NotChanged, result.Value!.Outcome);
    }

    [Fact]
    public async Task Reset_SourceUnavailable_CouldNotConfirm_StepsStillShown()
    {
        var (result, prompt, _) = await RunAsync(new UnavailableReadings());

        var report = result.Value!;
        Assert.Equal(CbsOutcome.CouldNotConfirm, report.Outcome);
        Assert.Null(report.Before);
        Assert.Null(report.After);
        Assert.Equal(GuidedCbsResetAction.DefaultSteps.Count, prompt.Asked.Count(a => a.StartsWith("step:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Reset_BeforeUnreadableButAfterReadable_CouldNotConfirm()
    {
        var (result, _, _) = await RunAsync(new FakeCbsSource(null, AfterReset));

        Assert.Equal(CbsOutcome.CouldNotConfirm, result.Value!.Outcome);
    }

    [Fact]
    public async Task Reset_OwnerStopsAtStepTwo_Cancelled_NoAfterRead()
    {
        var source = new FakeCbsSource(Before, AfterReset);

        var (result, prompt, log) = await RunAsync(source, prompt: new FakePrompt(stopAtStep: 2), steps: ["One", "Two", "Three"]);

        Assert.Equal(CbsOutcome.Cancelled, result.Value!.Outcome);
        Assert.Equal(1, source.ReadCount);
        Assert.Equal(["summary", "step:One", "step:Two"], prompt.Asked);
        Assert.Contains(log.Entries, e => e.Step == LogStep.Action && e.Detail.Contains("stopped at step 2"));
    }

    [Fact]
    public async Task Steps_ShownInOrder()
    {
        var (_, prompt, _) = await RunAsync(new FakeCbsSource(Before, AfterReset), steps: ["First", "Second", "Third"]);

        Assert.Equal(["summary", "step:First", "step:Second", "step:Third"], prompt.Asked);
    }

    [Fact]
    public void DefaultSteps_AreGeneric_AndNonEmpty()
    {
        Assert.NotEmpty(GuidedCbsResetAction.DefaultSteps);
        Assert.Contains(GuidedCbsResetAction.DefaultSteps, s => s.Contains("owner's manual"));
    }

    [Fact]
    public void MinimumVolts_Is12Point2() =>
        Assert.Equal(12.2, new GuidedCbsResetAction(new UnavailableReadings()).MinimumVolts(new SafetyLimits()));

    [Fact]
    public async Task Reset_ThroughRunner_LowVoltage12Point1_Refused_NoStepsShown()
    {
        var (result, prompt, _) = await RunAsync(new FakeCbsSource(Before, AfterReset), volts: 12.1);

        Assert.Equal(RunStatus.RefusedUnsafe, result.Status);
        Assert.Empty(prompt.Asked);
    }

    [Fact]
    public async Task Summary_ShowsCurrentValues_WhenReadable()
    {
        var (_, prompt, _) = await RunAsync(new FakeCbsSource(Before, AfterReset));

        var summary = Assert.Single(prompt.Summaries);
        Assert.Contains(summary.Lines, l => l.Contains("Test item A") && l.Contains("1500 km") && l.Contains("60 days"));
    }

    [Fact]
    public async Task Summary_SaysConfirmationIsNotPossible_WhenNotReadable()
    {
        var (_, prompt, _) = await RunAsync(new UnavailableReadings());

        var summary = Assert.Single(prompt.Summaries);
        Assert.Contains(summary.Lines, l => l.Contains("can't be read for this car yet"));
    }
}
