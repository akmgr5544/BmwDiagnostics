using System.Net;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.Actions;
using Diag.Services.ClearFaults;
using Diag.Services.HealthCheck;
using Diag.Services.Providers;
using Diag.Services.Safety;
using Diag.Services.SessionLog;
using Diag.Services.Snapshots;
using Diag.Services.Tests.Support;
using Diag.Simulator;
using Diag.Transports.Enet;
using static Diag.Services.Tests.Support.TestPack;

namespace Diag.Services.Tests.ClearFaults;

public class ClearFaultsTests
{
    private const string FakeVin = "WBA00000000000001";
    private static readonly DtcRecord Engine = new(EngineCode, DtcStatus.TestFailed | DtcStatus.Confirmed);
    private static readonly DtcRecord Body = new(BodyCode, DtcStatus.Confirmed);

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(15)).Token;

    private static VirtualCar Car(
        Dictionary<byte, IReadOnlyList<DtcRecord>>? dtcs = null,
        IReadOnlySet<byte>? silent = null,
        IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? reraised = null,
        IReadOnlyDictionary<byte, byte>? refusals = null,
        IReadOnlySet<byte>? silentAfterClear = null,
        IReadOnlyDictionary<byte, int>? busy = null) => new(
        FakeVin,
        0x10,
        new Dictionary<(byte Ecu, ushort Did), byte[]>(),
        Dtcs: dtcs ?? new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [Engine], [0x40] = [Body] },
        SilentEcus: silent,
        ReraisedAfterClear: reraised,
        ClearRefusals: refusals,
        SilentAfterClear: silentAfterClear,
        BusyBeforeAnswer: busy);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly VirtualGateway _gateway;
        private readonly EnetTransport _transport;

        private Rig(VirtualGateway gateway, EnetTransport transport, UdsClient client, KnowledgePack pack)
        {
            _gateway = gateway;
            _transport = transport;
            Client = client;
            Pack = pack;
        }

        public UdsClient Client { get; }

        public KnowledgePack Pack { get; }

        public FakePrompt Prompt { get; init; } = new();

        public FakeSessionLog Log { get; init; } = new();

        public FakeSnapshotStore Snapshots { get; init; } = new();

        public IReadOnlyList<byte> ClearedUnits => _gateway.ClearedUnits;

        public static async Task<Rig> StartAsync(
            VirtualCar car, FakePrompt? prompt = null, FakeSessionLog? log = null, FakeSnapshotStore? snapshots = null)
        {
            var gateway = await VirtualGateway.StartAsync(car);
            var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gateway.TcpPort, Ct());
            var client = new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(300), BusyRetryDelay = TimeSpan.Zero };
            return new Rig(gateway, transport, client, DemoLike())
            {
                Prompt = prompt ?? new FakePrompt(),
                Log = log ?? new FakeSessionLog(),
                Snapshots = snapshots ?? new FakeSnapshotStore(),
            };
        }

        public async Task<RunResult<ClearReport>> RunAsync(CancellationToken? ct = null)
        {
            var action = new ClearFaultsAction(
                new HealthCheckService(Client, Pack),
                new HealthCheckOptions(),
                Snapshots,
                new ClearOptions(TimeSpan.Zero),
                TimeProvider.System);
            var readings = new FixedReadings(12.6, IgnitionState.OnEngineOff);
            var runner = new GuardedActionRunner(
                Client, new SafetyGuard(readings, readings), new SafetyLimits(), Prompt, Log, TimeProvider.System);
            return await runner.RunAsync(action, ct ?? Ct());
        }

        public async ValueTask DisposeAsync()
        {
            await _transport.DisposeAsync();
            await _gateway.DisposeAsync();
        }
    }

    [Fact]
    public async Task Clear_TwoUnits_BothCleared_SnapshotSavedBeforeFirstClear()
    {
        await using var rig = await Rig.StartAsync(Car());
        var clearedWhenSaved = -1;
        rig.Snapshots.OnSave = () => clearedWhenSaved = rig.ClearedUnits.Count;

        var result = await rig.RunAsync();

        Assert.Equal(RunStatus.Completed, result.Status);
        var report = result.Value!;
        Assert.Equal([(byte)0x12, (byte)0x40], report.Cleared.Select(c => c.Unit));
        Assert.Empty(report.CameBack);
        Assert.Empty(report.DidNotRespond);
        Assert.False(report.NothingToClear);
        Assert.Equal(0, clearedWhenSaved);
        Assert.Equal(
            [new SavedFault(0x12, EngineCode, Engine.Status), new SavedFault(0x40, BodyCode, Body.Status)],
            Assert.Single(rig.Snapshots.Saved));
        Assert.Equal([(byte)0x12, (byte)0x40], rig.ClearedUnits);
    }

    [Fact]
    public async Task Clear_ReraisedCode_ReportedAsCameBackPersisted_WithPackExplanation()
    {
        var reraised = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [Engine] };
        await using var rig = await Rig.StartAsync(Car(reraised: reraised));

        var report = (await rig.RunAsync()).Value!;

        Assert.Equal([(byte)0x40], report.Cleared.Select(c => c.Unit));
        var returned = Assert.Single(report.CameBack);
        Assert.Equal(0x12, returned.Unit);
        Assert.Equal(ComebackKind.Persisted, returned.Kind);
        Assert.True(returned.Fault.IsDescribed);
        Assert.Equal("Exhaust gas sensor reading too low", returned.Fault.Info!.Title.Get("en"));
    }

    [Fact]
    public async Task Clear_NewCodeAfterClear_CameBackNew()
    {
        var other = new DtcRecord(0x000001, DtcStatus.Confirmed);
        var reraised = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [other] };
        await using var rig = await Rig.StartAsync(Car(reraised: reraised));

        var report = (await rig.RunAsync()).Value!;

        Assert.Contains(report.Cleared, c => c.Unit == 0x12 && c.Fault.Dtc.Code == EngineCode);
        var returned = Assert.Single(report.CameBack);
        Assert.Equal(0x000001u, returned.Fault.Dtc.Code);
        Assert.Equal(ComebackKind.New, returned.Kind);
    }

    [Fact]
    public async Task Clear_UnitRefusesClear_ReportedWithReason_OtherUnitsStillCleared()
    {
        var refusals = new Dictionary<byte, byte> { [0x12] = 0x22 };
        await using var rig = await Rig.StartAsync(Car(refusals: refusals));

        var report = (await rig.RunAsync()).Value!;

        var problem = Assert.Single(report.DidNotRespond);
        Assert.Equal(0x12, problem.Unit);
        Assert.Contains("conditions not correct", problem.Reason);
        Assert.Single(problem.FaultsBefore);
        Assert.Equal([(byte)0x40], report.Cleared.Select(c => c.Unit));
        Assert.Equal([(byte)0x40], rig.ClearedUnits);
    }

    [Fact]
    public async Task Clear_UnitSilentOnReRead_NotConfirmedCleared_NeverInCleared()
    {
        await using var rig = await Rig.StartAsync(Car(silentAfterClear: new HashSet<byte> { 0x12 }));

        var report = (await rig.RunAsync()).Value!;

        var problem = Assert.Single(report.DidNotRespond);
        Assert.Equal(0x12, problem.Unit);
        Assert.Contains("not confirmed cleared", problem.Reason);
        Assert.Equal([(byte)0x40], report.Cleared.Select(c => c.Unit));
        Assert.Empty(report.CameBack);
    }

    [Fact]
    public async Task Clear_UnitUnreadableFirstThenAnswering_FaultsAreBeforeUnknown()
    {
        // Four busy answers use up the first read and its three retries; the re-read is answered normally.
        var busy = new Dictionary<byte, int> { [0x12] = 4 };
        await using var rig = await Rig.StartAsync(Car(busy: busy));

        var report = (await rig.RunAsync()).Value!;

        var returned = Assert.Single(report.CameBack);
        Assert.Equal(0x12, returned.Unit);
        Assert.Equal(ComebackKind.BeforeUnknown, returned.Kind);
        Assert.Equal([(byte)0x40], report.Cleared.Select(c => c.Unit));
        Assert.Equal([(byte)0x40], rig.ClearedUnits);
    }

    [Fact]
    public async Task Clear_NoFaults_NoPrompt_NoClearSent_NoSnapshot()
    {
        var none = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [], [0x40] = [] };
        await using var rig = await Rig.StartAsync(Car(none));

        var result = await rig.RunAsync();

        Assert.Equal(RunStatus.Completed, result.Status);
        Assert.True(result.Value!.NothingToClear);
        Assert.Empty(rig.Prompt.Asked);
        Assert.Empty(rig.ClearedUnits);
        Assert.Empty(rig.Snapshots.Saved);
    }

    [Fact]
    public async Task Clear_NoFaultsButRequiredUnitSilent_NothingToClear_ButTheUnitIsListed()
    {
        var none = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [] };
        await using var rig = await Rig.StartAsync(Car(none, silent: new HashSet<byte> { 0x40 }));

        var report = (await rig.RunAsync()).Value!;

        Assert.True(report.NothingToClear);
        Assert.Equal(0x40, Assert.Single(report.DidNotRespond).Unit);
        Assert.Empty(rig.ClearedUnits);
    }

    [Fact]
    public async Task Clear_SnapshotSaveFails_NothingIsWritten()
    {
        await using var rig = await Rig.StartAsync(Car(), snapshots: new FakeSnapshotStore { ThrowOnSave = true });

        var result = await rig.RunAsync();

        Assert.Equal(RunStatus.Failed, result.Status);
        Assert.Empty(rig.ClearedUnits);
    }

    [Fact]
    public async Task Clear_CancelledAfterFirstUnit_LogsInterrupted_SnapshotExists()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var log = new FakeSessionLog
        {
            // Cancels the run the moment the first unit's clear has been recorded as accepted.
            FailWhen = e =>
            {
                if (e.Step == LogStep.Action && e.Detail == "Clear accepted.")
                {
                    cts.Cancel();
                }

                return false;
            },
        };
        await using var rig = await Rig.StartAsync(Car(), log: log);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.RunAsync(cts.Token));

        Assert.Equal([(byte)0x12], rig.ClearedUnits);
        Assert.Single(rig.Snapshots.Saved);
        Assert.Equal(LogStep.Interrupted, log.Entries[^1].Step);
        Assert.Contains("0x12", log.Entries[^1].Detail);
    }

    [Fact]
    public async Task Clear_CancelledJustBeforeTheSend_StillRecordsTheAttempt()
    {
        // The attempt is recorded BEFORE the clear is sent, so a Ctrl+C at any moment can't leave a write unrecorded.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var log = new FakeSessionLog
        {
            FailWhen = e =>
            {
                if (e.Step == LogStep.Action && e.Detail == "Sending clear.")
                {
                    cts.Cancel();
                }

                return false;
            },
        };
        await using var rig = await Rig.StartAsync(Car(), log: log);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.RunAsync(cts.Token));

        Assert.Contains(log.Entries, e => e.Step == LogStep.Action && e.Unit == 0x12 && e.Detail == "Sending clear.");
        Assert.Equal(LogStep.Interrupted, log.Entries[^1].Step);
    }

    [Fact]
    public async Task Clear_LogFailsAfterTheFirstClear_FailedAfterChange_NamesTheUnit_AndStopsClearing()
    {
        var log = new FakeSessionLog { FailWhen = e => e.Step == LogStep.Action && e.Detail == "Clear accepted." };
        await using var rig = await Rig.StartAsync(Car(), log: log);

        var result = await rig.RunAsync();

        Assert.Equal(RunStatus.FailedAfterChange, result.Status);
        Assert.Contains(result.Messages, m => m.Contains("0x12"));
        Assert.Equal([(byte)0x12], rig.ClearedUnits);
        Assert.Single(rig.Snapshots.Saved);
    }

    [Fact]
    public async Task Clear_DuplicateCodeAfterTheClear_DoesNotCrash_AndNoCodeReachesTheAuditLog()
    {
        var reraised = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [Engine, Engine] };
        await using var rig = await Rig.StartAsync(Car(reraised: reraised));

        var result = await rig.RunAsync();

        Assert.Equal(RunStatus.Completed, result.Status);
        var returned = Assert.Single(result.Value!.CameBack);
        Assert.Equal(ComebackKind.Persisted, returned.Kind);
        Assert.All(rig.Log.Entries, e => Assert.DoesNotContain("12A4B1", e.Detail, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Clear_DuplicateCodeBeforeTheClear_IsReportedOnce()
    {
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [Engine, Engine], [0x40] = [Body] };
        await using var rig = await Rig.StartAsync(Car(dtcs));

        var report = (await rig.RunAsync()).Value!;

        Assert.Equal(
            [((byte)0x12, EngineCode), ((byte)0x40, BodyCode)],
            report.Cleared.Select(c => (c.Unit, c.Fault.Dtc.Code)));
    }

    [Fact]
    public async Task Summary_NamesUnitsAndFaults_AndEndsWithTheReadinessWarning()
    {
        await using var rig = await Rig.StartAsync(Car());

        await rig.RunAsync();

        var summary = Assert.Single(rig.Prompt.Summaries);
        Assert.Equal("Clear fault codes", summary.Title);
        Assert.False(summary.NothingToDo);
        Assert.Contains(summary.Lines, l => l.Contains("Engine computer"));
        Assert.Contains(summary.Lines, l => l.Contains("Exhaust gas sensor reading too low"));
        Assert.Equal(ClearFaultsAction.ReadinessWarning, summary.Lines[^1]);
        Assert.Contains("emissions-readiness", ClearFaultsAction.ReadinessWarning);
    }

    [Fact]
    public async Task AuditLog_ContainsNoFaultCodes()
    {
        var reraised = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [Engine] };
        await using var rig = await Rig.StartAsync(Car(reraised: reraised));

        await rig.RunAsync();

        Assert.NotEmpty(rig.Log.Entries);
        foreach (var entry in rig.Log.Entries)
        {
            foreach (var code in new[] { EngineCode, BodyCode })
            {
                Assert.DoesNotContain(code.ToString("X6"), entry.Detail, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(code.ToString(), entry.Detail);
            }
        }

        Assert.Contains(rig.Log.Entries, e => e.Step == LogStep.Verification && e.Detail.Contains("cleared"));
    }
}
