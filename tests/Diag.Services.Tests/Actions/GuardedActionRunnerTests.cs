using Diag.Protocols.Uds;
using Diag.Services.Actions;
using Diag.Services.Providers;
using Diag.Services.Safety;
using Diag.Services.SessionLog;
using Diag.Services.Tests.Support;

namespace Diag.Services.Tests.Actions;

public class GuardedActionRunnerTests
{
    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    private sealed class TestAction(bool nothingToDo = false) : GuardedAction<string>
    {
        public bool PrepareCalled { get; private set; }

        public bool Executed { get; private set; }

        public bool HadWriteContext { get; private set; }

        public Exception? PrepareThrows { get; init; }

        public Exception? ExecuteThrows { get; init; }

        public bool TryWrite { get; init; }

        public double? MinimumOverride { get; init; }

        public override string Id => "test-action";

        public override double MinimumVolts(SafetyLimits limits) => MinimumOverride ?? limits.ClearFaultsMinVolts;

        public override Task<ActionSummary> PrepareAsync(ActionContext context, CancellationToken ct)
        {
            PrepareCalled = true;
            return PrepareThrows is { } ex
                ? Task.FromException<ActionSummary>(ex)
                : Task.FromResult(new ActionSummary("Do the test thing", ["Line one", "Line two"], nothingToDo));
        }

        public override async Task<string> ExecuteAsync(ActionContext context, WriteContext write, CancellationToken ct)
        {
            Executed = true;
            await context.LogAsync(LogStep.Action, "Did it.", unit: 0x12);
            if (TryWrite)
            {
                try
                {
                    await write.ClearFaultsAsync(0x12, ct);
                }
                catch (TimeoutException)
                {
                    // The silent test transport never answers; the clear was still sent.
                }
            }

            HadWriteContext = write is not null;

            if (ExecuteThrows is { } ex)
            {
                throw ex;
            }

            return "done";
        }
    }

    private sealed record Harness(GuardedActionRunner Runner, FakePrompt Prompt, FakeSessionLog Log, NullTransport Transport);

    private static Harness Build(
        double? volts = 12.6,
        IgnitionState ignition = IgnitionState.OnEngineOff,
        FakePrompt? prompt = null,
        FakeSessionLog? log = null)
    {
        prompt ??= new FakePrompt();
        log ??= new FakeSessionLog();
        var readings = new FixedReadings(volts, ignition);
        var transport = new NullTransport();
        var runner = new GuardedActionRunner(
            new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(50) },
            new SafetyGuard(readings, readings),
            new SafetyLimits(),
            prompt,
            log,
            new ManualTimeProvider(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero)));
        return new Harness(runner, prompt, log, transport);
    }

    [Fact]
    public async Task HappyPath_RunsInOrder_AndLogsEveryStep()
    {
        var h = Build();
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.Equal("done", result.Value);
        Assert.False(result.RecordingFailed);
        Assert.True(action.Executed);
        Assert.True(action.HadWriteContext);
        Assert.Equal(["summary"], h.Prompt.Asked);
        Assert.Equal(
            [LogStep.PreCheck, LogStep.PreCheck, LogStep.Summary, LogStep.Confirmation, LogStep.Action, LogStep.Result],
            h.Log.Entries.Select(e => e.Step));
        Assert.All(h.Log.Entries, e => Assert.Equal("test-action", e.ActionId));
        Assert.Contains("Battery 12.6 V", h.Log.Entries[1].Detail);
        Assert.Equal((byte?)0x12, h.Log.Entries[4].Unit);
    }

    [Fact]
    public async Task ShowChecks_IsCalledOnceWithTheGuardResult()
    {
        var h = Build();

        await h.Runner.RunAsync(new TestAction(), Ct());

        var shown = Assert.Single(h.Prompt.ChecksShown);
        Assert.Contains("Battery 12.6 V", shown.Measured);
        Assert.False(shown.IsRefused);
    }

    [Fact]
    public async Task ShowChecks_IsCalledBeforeARefusal()
    {
        var h = Build(volts: 11.0);

        var result = await h.Runner.RunAsync(new TestAction(), Ct());

        Assert.Equal(RunStatus.RefusedUnsafe, result.Status);
        var shown = Assert.Single(h.Prompt.ChecksShown);
        Assert.Single(shown.Refusals);
    }

    [Fact]
    public async Task ShowChecks_IsCalledBeforeTheOwnerQuestions()
    {
        var h = Build(volts: null);

        await h.Runner.RunAsync(new TestAction(), Ct());

        var shown = Assert.Single(h.Prompt.ChecksShown);
        Assert.Equal("charger", Assert.Single(shown.FactsToConfirm).Key);
        Assert.Equal(["checks", "fact:charger", "summary"], h.Prompt.Events);
    }

    [Fact]
    public async Task Summary_LogsTheTitleButNotTheLines()
    {
        // The lines shown to the owner may name fault codes; the audit log must never hold them.
        var h = Build();

        await h.Runner.RunAsync(new TestAction(), Ct());

        var summary = Assert.Single(h.Log.Entries, e => e.Step == LogStep.Summary);
        Assert.Contains("Do the test thing", summary.Detail);
        Assert.DoesNotContain("Line one", summary.Detail);
        Assert.DoesNotContain("Line two", summary.Detail);
    }

    [Fact]
    public async Task LowVoltage_Refused_ActionNeverExecutes()
    {
        var h = Build(volts: 11.0);
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.RefusedUnsafe, result.Status);
        Assert.Contains("Battery voltage is 11.0 V; at least 12.0 V is needed.", Assert.Single(result.Messages));
        Assert.False(action.Executed);
        Assert.False(action.PrepareCalled);
        Assert.Empty(h.Prompt.Asked);
        Assert.Equal(LogStep.Result, h.Log.Entries[^1].Step);
    }

    [Fact]
    public async Task EngineRunning_Refused()
    {
        var h = Build(ignition: IgnitionState.EngineRunning);
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.RefusedUnsafe, result.Status);
        Assert.False(action.Executed);
    }

    [Fact]
    public async Task MinimumVoltsComesFromTheAction()
    {
        var h = Build(volts: 12.1);
        var action = new TestAction { MinimumOverride = 12.2 };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.RefusedUnsafe, result.Status);
        Assert.False(action.Executed);
    }

    [Fact]
    public async Task UnreadableVoltage_OwnerSaysNo_NotConfirmed_NoExecute()
    {
        var h = Build(volts: null, prompt: new FakePrompt(confirmFacts: false));
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.NotConfirmed, result.Status);
        Assert.Equal(["fact:charger"], h.Prompt.Asked);
        Assert.False(action.Executed);
        Assert.False(action.PrepareCalled);
    }

    [Fact]
    public async Task UnreadableVoltage_OwnerSaysYes_Runs_AndLogSaysConfirmedNotMeasured()
    {
        var h = Build(volts: null);
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.Equal(["fact:charger", "summary"], h.Prompt.Asked);
        var confirmation = Assert.Single(h.Log.Entries, e => e.Step == LogStep.Confirmation && e.Detail.Contains("not measured"));
        Assert.Contains("charger", confirmation.Detail);
    }

    [Fact]
    public async Task OwnerDeclinesSummary_NotConfirmed()
    {
        var h = Build(prompt: new FakePrompt(confirmSummary: false));
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.NotConfirmed, result.Status);
        Assert.Equal(["Nothing was changed."], result.Messages);
        Assert.False(action.Executed);
    }

    [Fact]
    public async Task NothingToDo_SkipsConfirmation_StillExecutes()
    {
        var h = Build();
        var action = new TestAction(nothingToDo: true);

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.Empty(h.Prompt.Asked);
        Assert.True(action.Executed);
    }

    [Fact]
    public async Task LogThrowsAtStart_CouldNotRecord_NoExecute()
    {
        var h = Build(log: new FakeSessionLog { FailWhen = _ => true });
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.CouldNotRecord, result.Status);
        Assert.Equal(["The activity log can't be written, so nothing was changed."], result.Messages);
        Assert.False(action.Executed);
        Assert.False(action.PrepareCalled);
    }

    [Fact]
    public async Task LogThrowsBeforeTheAction_CouldNotRecord_NoExecute()
    {
        var h = Build(log: new FakeSessionLog { FailWhen = e => e.Step == LogStep.Confirmation });
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.CouldNotRecord, result.Status);
        Assert.False(action.Executed);
    }

    [Fact]
    public async Task PrepareThrows_Failed_NoExecute()
    {
        var h = Build();
        var action = new TestAction { PrepareThrows = new IOException("Could not read the car.") };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Equal(["Could not read the car."], result.Messages);
        Assert.False(action.Executed);
    }

    [Fact]
    public async Task ExecuteThrows_Failed_LogsResult()
    {
        var h = Build();
        var action = new TestAction { ExecuteThrows = new InvalidOperationException("Boom.") };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Equal(["Boom."], result.Messages);
        var last = h.Log.Entries[^1];
        Assert.Equal(LogStep.Result, last.Step);
        // The audit log keeps only the exception's type for unknown exceptions (its message could name a fault code).
        Assert.Contains("InvalidOperationException", last.Detail);
        Assert.DoesNotContain("Boom.", last.Detail);
    }

    [Fact]
    public async Task ExecuteCancelled_LogsInterrupted_AndRethrows()
    {
        var h = Build();
        var action = new TestAction { ExecuteThrows = new OperationCanceledException() };

        await Assert.ThrowsAsync<OperationCanceledException>(() => h.Runner.RunAsync(action, Ct()));

        Assert.Equal(LogStep.Interrupted, h.Log.Entries[^1].Step);
    }

    [Fact]
    public async Task LogFailsAfterAction_RecordingFailedTrue_ResultKept()
    {
        var h = Build(log: new FakeSessionLog { FailWhen = e => e.Step == LogStep.Result });
        var action = new TestAction();

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.Equal("done", result.Value);
        Assert.True(result.RecordingFailed);
    }

    [Fact]
    public async Task NothingToDo_ActionCannotWrite_AndNothingIsSent()
    {
        var h = Build();
        var action = new TestAction(nothingToDo: true) { TryWrite = true };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Contains("nothing to change", Assert.Single(result.Messages));
        Assert.Equal(0, h.Transport.SendCount);
    }

    [Fact]
    public async Task ExecuteFailsAfterAWrite_FailedAfterChange_NamesTheUnits()
    {
        var h = Build();
        var action = new TestAction { TryWrite = true, ExecuteThrows = new InvalidOperationException("Boom.") };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.FailedAfterChange, result.Status);
        Assert.Equal(1, h.Transport.SendCount);
        Assert.Contains(result.Messages, m => m.Contains("0x12"));
        Assert.Contains(result.Messages, m => m.Contains("Boom."));
        var last = h.Log.Entries[^1];
        Assert.Equal(LogStep.Result, last.Step);
        Assert.Contains("after the car was changed", last.Detail);
        Assert.Contains("0x12", last.Detail);
    }

    [Fact]
    public async Task UnexpectedExceptionMessage_IsNotWrittenToTheAuditLog_ButTheOwnerStillSeesIt()
    {
        // An unexpected exception's message could contain anything, including a fault code.
        var h = Build();
        var action = new TestAction { ExecuteThrows = new ArgumentException("An item with the same key 12A4B1 was already added.") };

        var result = await h.Runner.RunAsync(action, Ct());

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Contains("12A4B1", Assert.Single(result.Messages));
        Assert.All(h.Log.Entries, e => Assert.DoesNotContain("12A4B1", e.Detail));
        Assert.Contains("ArgumentException", h.Log.Entries[^1].Detail);
    }

    [Fact]
    public async Task KnownSafeExceptionMessage_IsKeptInTheAuditLog()
    {
        var h = Build();
        var action = new TestAction { ExecuteThrows = new UdsNegativeResponseException(0x14, 0x22) };

        await h.Runner.RunAsync(action, Ct());

        Assert.Contains("conditions not correct", h.Log.Entries[^1].Detail);
    }

    [Fact]
    public async Task Cancelled_AfterAWrite_InterruptedEntryNamesTheUnit()
    {
        var h = Build();
        var action = new TestAction { TryWrite = true, ExecuteThrows = new OperationCanceledException() };

        await Assert.ThrowsAsync<OperationCanceledException>(() => h.Runner.RunAsync(action, Ct()));

        var last = h.Log.Entries[^1];
        Assert.Equal(LogStep.Interrupted, last.Step);
        Assert.Contains("0x12", last.Detail);
    }
}
