using System.Net;
using Diag.Knowledge.Model;
using Diag.Protocols.Transport;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Tests.Support;
using Diag.Simulator;
using Diag.Transports.Enet;
using static Diag.Services.Tests.Support.TestPack;

namespace Diag.Services.Tests.HealthCheck;

public class HealthCheckServiceTests
{
    private const string FakeVin = "WBA00000000000001";

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    private static VirtualCar Car(
        Dictionary<byte, IReadOnlyList<DtcRecord>>? dtcs = null, params byte[] silent) => new(
        FakeVin,
        0x10,
        new Dictionary<(byte Ecu, ushort Did), byte[]>(),
        Dtcs: dtcs,
        SilentEcus: silent.ToHashSet());

    private static Dictionary<byte, IReadOnlyList<DtcRecord>> DemoFaults() => new()
    {
        [0x12] = [new DtcRecord(EngineCode, DtcStatus.TestFailed | DtcStatus.Confirmed)],
        [0x40] = [new DtcRecord(BodyCode, DtcStatus.Confirmed)],
    };

    /// <summary>Runs a scan against a simulated car over loopback ENET, like the real app does.</summary>
    private static async Task<HealthReport> ScanSimulatedAsync(
        VirtualCar car,
        KnowledgePack pack,
        HealthCheckOptions? options = null,
        Func<IDiagTransport, IDiagTransport>? wrap = null)
    {
        await using var gateway = await VirtualGateway.StartAsync(car);
        await using var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gateway.TcpPort, Ct());
        var used = wrap?.Invoke(transport) ?? transport;
        var client = new UdsClient(used) { P2 = TimeSpan.FromMilliseconds(300) };
        var service = new HealthCheckService(client, pack);
        return await service.RunAsync(options ?? new HealthCheckOptions(), null, Ct());
    }

    private static byte[] EmptyFaultList(byte target, byte[] request) => [0x59, 0x02, 0xFF];

    [Fact]
    public async Task DemoLikeCar_ReportsFaultsJoinedWithPack()
    {
        var report = await ScanSimulatedAsync(Car(DemoFaults(), silent: 0x63), DemoLike());

        Assert.Equal(new byte[] { 0x10, 0x12, 0x40, 0x63 }, report.Modules.Select(m => m.Address));
        Assert.Equal(
            [ModuleStatus.Ok, ModuleStatus.HasFaults, ModuleStatus.HasFaults, ModuleStatus.NoReply],
            report.Modules.Select(m => m.Status));

        var engine = Assert.Single(report.Modules[1].Faults);
        Assert.True(engine.IsDescribed);
        Assert.Equal(Severity.Soon, engine.Severity);
        Assert.True(engine.Dtc.IsActive);
        Assert.Equal("Engine computer", report.Modules[1].Module!.Name.Get("en"));

        var body = Assert.Single(report.Modules[2].Faults);
        Assert.Equal(Severity.Info, body.Severity);
        Assert.False(body.Dtc.IsActive);

        Assert.True(report.Modules[3].Optional);
        Assert.True(report.IsComplete);
        Assert.Equal(Verdict.CheckSoon, report.Verdict);
    }

    [Fact]
    public async Task UndescribedCode_HasNullInfo_VerdictUnknown()
    {
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [new DtcRecord(0x000001, DtcStatus.Confirmed)] };

        var report = await ScanSimulatedAsync(Car(dtcs), DemoLike());

        var fault = Assert.Single(report.Modules.Single(m => m.Address == 0x12).Faults);
        Assert.Null(fault.Info);
        Assert.False(fault.IsDescribed);
        Assert.Equal(Severity.Unknown, fault.Severity);
        Assert.Equal(Verdict.Unknown, report.Verdict);
    }

    [Fact]
    public async Task PackModuleNotInCar_IsNotPresent_AndNextModuleStillReads()
    {
        var pack = WithModules(Module(0x10, "Gateway"), Module(0x20, "Not fitted"), Module(0x40, "Body computer"));
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x40] = [new DtcRecord(BodyCode, DtcStatus.Confirmed)] };

        var report = await ScanSimulatedAsync(Car(dtcs), pack);

        Assert.Equal(ModuleStatus.NotPresent, report.Modules.Single(m => m.Address == 0x20).Status);
        var body = report.Modules.Single(m => m.Address == 0x40);
        Assert.Equal(ModuleStatus.HasFaults, body.Status);
        Assert.Equal(BodyCode, Assert.Single(body.Faults).Dtc.Code);
        Assert.Equal(new byte[] { 0x10, 0x40 }, report.Present.Select(m => m.Address));
        Assert.True(report.IsComplete);
    }

    [Fact]
    public async Task RequiredModuleSilent_ReportIncomplete()
    {
        var report = await ScanSimulatedAsync(Car(silent: 0x12), DemoLike());

        Assert.Equal(ModuleStatus.NoReply, report.Modules.Single(m => m.Address == 0x12).Status);
        Assert.False(report.IsComplete);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public async Task ProbeAll_FindsUnlistedEcu_WithNullModule()
    {
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x29] = [] };

        var report = await ScanSimulatedAsync(Car(dtcs), WithModules(Module(0x10, "Gateway")), new HealthCheckOptions(ProbeAllAddresses: true));

        Assert.Equal(new byte[] { 0x10, 0x29 }, report.Modules.Select(m => m.Address));
        var extra = report.Modules[1];
        Assert.Null(extra.Module);
        Assert.Equal(ModuleStatus.Ok, extra.Status);
        Assert.False(extra.Optional);
    }

    [Fact]
    public async Task ProbeAll_FindsUnitsBelow0x10()
    {
        // A real F36 has units at 0x01 (with active faults) and 0x0D; probing from 0x10 missed both.
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>>
        {
            [0x01] = [new DtcRecord(0x93090A, (DtcStatus)0xAF)],
            [0x0D] = [],
        };

        var report = await ScanSimulatedAsync(Car(dtcs), WithModules(Module(0x10, "Gateway")), new HealthCheckOptions(ProbeAllAddresses: true));

        Assert.Equal(new byte[] { 0x01, 0x0D, 0x10 }, report.Modules.Select(m => m.Address));
        Assert.Equal(ModuleStatus.HasFaults, report.Modules[0].Status);
    }

    [Fact]
    public async Task ProbeAll_SkipsFunctionalAddress0xDF_AndPackAddresses()
    {
        CountingTransport? counting = null;
        var pack = WithModules(Module(0x10, "Gateway"), Module(0x12, "Engine computer"));

        await ScanSimulatedAsync(
            Car(new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [] }),
            pack,
            new HealthCheckOptions(ProbeAllAddresses: true),
            t => counting = new CountingTransport(t));

        var targets = counting!.Targets;
        Assert.Equal(new byte[] { 0x10, 0x12 }, targets.Take(2));
        Assert.DoesNotContain((byte)0xDF, targets);
        Assert.All(targets.GroupBy(t => t), g => Assert.Single(g));
        Assert.Equal(Enumerable.Range(0x01, 0xEF - 0x01 + 1).Select(a => (byte)a).Where(a => a != 0xDF).Order(), targets.Order());
    }

    [Fact]
    public async Task MalformedFaultList_MarksOneModuleCouldNotRead_OthersStillRead()
    {
        var transport = new ScriptedTransport((target, request) =>
            target == 0x12 ? [0x59, 0x02, 0xFF, 0x12, 0xA4] : EmptyFaultList(target, request));
        var pack = WithModules(Module(0x10, "Gateway"), Module(0x12, "Engine computer"), Module(0x40, "Body computer"));
        var service = new HealthCheckService(new UdsClient(transport), pack);

        var report = await service.RunAsync(new HealthCheckOptions(), null, Ct());

        var engine = report.Modules.Single(m => m.Address == 0x12);
        Assert.Equal(ModuleStatus.CouldNotRead, engine.Status);
        Assert.Equal("Control unit 0x12 sent a fault list in an unexpected format.", engine.Detail);
        Assert.Equal(ModuleStatus.Ok, report.Modules.Single(m => m.Address == 0x10).Status);
        Assert.Equal(ModuleStatus.Ok, report.Modules.Single(m => m.Address == 0x40).Status);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public async Task NegativeResponse_MarksModuleCouldNotRead_WithDetail()
    {
        var transport = new ScriptedTransport((target, request) =>
            target == 0x12 ? [0x7F, 0x19, 0x11] : EmptyFaultList(target, request));
        var pack = WithModules(Module(0x10, "Gateway"), Module(0x12, "Engine computer"));
        var service = new HealthCheckService(new UdsClient(transport), pack);

        var report = await service.RunAsync(new HealthCheckOptions(), null, Ct());

        var engine = report.Modules.Single(m => m.Address == 0x12);
        Assert.Equal(ModuleStatus.CouldNotRead, engine.Status);
        Assert.False(string.IsNullOrWhiteSpace(engine.Detail));
    }

    [Fact]
    public async Task Progress_ReportsEachAddress_EndingAtTotal()
    {
        var transport = new ScriptedTransport(EmptyFaultList);
        var pack = WithModules(Module(0x40, "Body computer"), Module(0x10, "Gateway"), Module(0x12, "Engine computer"));
        var service = new HealthCheckService(new UdsClient(transport), pack);
        var progress = new RecordingProgress();

        await service.RunAsync(new HealthCheckOptions(), progress, Ct());

        Assert.Equal(
            [new HealthCheckProgress(1, 3, 0x10), new HealthCheckProgress(2, 3, 0x12), new HealthCheckProgress(3, 3, 0x40)],
            progress.Reports);
    }

    [Fact]
    public async Task StartedAtAndDuration_UseTimeProvider()
    {
        var start = new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var transport = new ScriptedTransport(EmptyFaultList) { OnSend = _ => clock.Advance(TimeSpan.FromSeconds(1)) };
        var pack = WithModules(Module(0x10, "Gateway"), Module(0x12, "Engine computer"), Module(0x40, "Body computer"));
        var service = new HealthCheckService(new UdsClient(transport), pack, clock);

        var report = await service.RunAsync(new HealthCheckOptions(), null, Ct());

        Assert.Equal(start, report.StartedAt);
        Assert.Equal(TimeSpan.FromSeconds(3), report.Duration);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        var transport = new ScriptedTransport(EmptyFaultList);
        var service = new HealthCheckService(new UdsClient(transport), DemoLike());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(new HealthCheckOptions(), null, cts.Token));
    }

    [Fact]
    public async Task CheckedEveryAddress_IsTrueOnlyWhenProbing()
    {
        var transport = new ScriptedTransport(EmptyFaultList);
        var service = new HealthCheckService(new UdsClient(transport), WithModules(Module(0x10, "Gateway")));

        var packOnly = await service.RunAsync(new HealthCheckOptions(), null, Ct());
        var probed = await service.RunAsync(new HealthCheckOptions(ProbeAllAddresses: true), null, Ct());

        Assert.False(packOnly.CheckedEveryAddress);
        Assert.True(probed.CheckedEveryAddress);
    }

    [Fact]
    public async Task ProbeAll_UnitSaysPendingThenGoesSilent_StaysInReport_VerdictIncomplete()
    {
        // 0x30 answers "response pending" and then nothing; every other probed address stays silent.
        var transport = new ScriptedTransport((target, request) => target switch
        {
            0x10 => EmptyFaultList(target, request),
            0x30 => [0x7F, 0x19, 0x78],
            _ => null,
        });
        var client = new UdsClient(transport) { P2Star = TimeSpan.FromMilliseconds(200) };
        var service = new HealthCheckService(client, WithModules(Module(0x10, "Gateway")));
        var options = new HealthCheckOptions(ProbeAllAddresses: true) { ProbeTimeout = TimeSpan.FromMilliseconds(5) };

        var report = await service.RunAsync(options, null, Ct());

        var unit = Assert.Single(report.Modules, m => m.Address == 0x30);
        Assert.Equal(ModuleStatus.NoReply, unit.Status);
        Assert.False(report.IsComplete);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
        Assert.DoesNotContain((byte)0x30, report.SilentAddresses);
    }

    [Fact]
    public async Task ProbeAll_AcknowledgedButSilentAddress_IsListed_NotCountedAgainstCompleteness()
    {
        // On the F36 some unfitted addresses (and sleeping units) are acknowledged by the gateway and then stay silent.
        var options = new HealthCheckOptions(ProbeAllAddresses: true) { ProbeTimeout = TimeSpan.FromMilliseconds(100) };

        var report = await ScanSimulatedAsync(Car(silent: 0x44), WithModules(Module(0x10, "Gateway")), options);

        Assert.Equal(new byte[] { 0x44 }, report.SilentAddresses);
        Assert.DoesNotContain(report.Modules, m => m.Address == 0x44);
        Assert.True(report.IsComplete);
        Assert.Equal(Verdict.AllClear, report.Verdict);
    }

    [Fact]
    public void ProbeTimeout_DefaultsToOneSecond()
    {
        // A real F36 took up to 990 ms to answer 19 02 (405 ms with mask 0x0D); 250 ms dropped working units.
        Assert.Equal(TimeSpan.FromSeconds(1), new HealthCheckOptions().ProbeTimeout);
    }

    /// <summary>Records reports synchronously (Progress&lt;T&gt; would post them asynchronously).</summary>
    private sealed class RecordingProgress : IProgress<HealthCheckProgress>
    {
        public List<HealthCheckProgress> Reports { get; } = [];

        public void Report(HealthCheckProgress value) => Reports.Add(value);
    }
}
