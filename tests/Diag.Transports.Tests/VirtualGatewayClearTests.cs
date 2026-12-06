using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Simulator;

namespace Diag.Transports.Tests;

public class VirtualGatewayClearTests
{
    private const string FakeVin = "WBA00000000000001";
    private static readonly DtcRecord EngineFault = new(0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed);
    private static readonly DtcRecord OtherFault = new(0x801C20, DtcStatus.Confirmed);

    private static readonly byte[] ClearRequest = [0x14, 0xFF, 0xFF, 0xFF];
    private static readonly byte[] ReadFaults = [0x19, 0x02, 0x0D];

    private static VirtualCar Car(
        IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? reraised = null,
        IReadOnlyDictionary<byte, byte>? refusals = null,
        IReadOnlySet<byte>? silentAfterClear = null,
        IReadOnlyDictionary<byte, int>? busy = null) => new(
        FakeVin,
        0x10,
        new Dictionary<(byte Ecu, ushort Did), byte[]>(),
        Dtcs: new Dictionary<byte, IReadOnlyList<DtcRecord>>
        {
            [0x12] = [EngineFault],
            [0x40] = [OtherFault],
        },
        ReraisedAfterClear: reraised,
        ClearRefusals: refusals,
        SilentAfterClear: silentAfterClear,
        BusyBeforeAnswer: busy);

    /// <summary>Sends one request and returns the UDS bytes of the answer, or null when none arrives in time.</summary>
    private static async Task<byte[]?> AskAsync(RawHsfz raw, byte ecu, byte[] uds)
    {
        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, ecu, uds));
        await raw.ReadAsync(); // ack
        try
        {
            return (await raw.ReadAsync(TimeSpan.FromMilliseconds(400))).UdsData.ToArray();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static byte[] Records(params DtcRecord[] records) =>
    [
        0x59, 0x02, 0xFF,
        .. records.SelectMany(r => new[] { (byte)(r.Code >> 16), (byte)(r.Code >> 8), (byte)r.Code, (byte)r.Status }),
    ];

    [Fact]
    public async Task Clear_EmptiesTheUnitsFaultList()
    {
        await using var gw = await VirtualGateway.StartAsync(Car());
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Equal(Records(EngineFault), await AskAsync(raw, 0x12, ReadFaults));
        Assert.Equal(new byte[] { 0x54 }, await AskAsync(raw, 0x12, ClearRequest));
        Assert.Equal(Records(), await AskAsync(raw, 0x12, ReadFaults));
        Assert.Equal(Records(OtherFault), await AskAsync(raw, 0x40, ReadFaults));
    }

    [Fact]
    public async Task Clear_ReraisedCodesAppearAfterTheClear()
    {
        var reraised = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [EngineFault] };
        await using var gw = await VirtualGateway.StartAsync(Car(reraised: reraised));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Equal(new byte[] { 0x54 }, await AskAsync(raw, 0x12, ClearRequest));
        Assert.Equal(Records(EngineFault), await AskAsync(raw, 0x12, ReadFaults));
    }

    [Fact]
    public async Task Clear_RefusedUnit_AnswersNegativeAndKeepsItsFaults()
    {
        var refusals = new Dictionary<byte, byte> { [0x12] = 0x22 };
        await using var gw = await VirtualGateway.StartAsync(Car(refusals: refusals));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Equal(new byte[] { 0x7F, 0x14, 0x22 }, await AskAsync(raw, 0x12, ClearRequest));
        Assert.Equal(Records(EngineFault), await AskAsync(raw, 0x12, ReadFaults));
    }

    [Fact]
    public async Task Clear_UnitSilentAfterClear_NeverAnswersTheNextRead()
    {
        await using var gw = await VirtualGateway.StartAsync(Car(silentAfterClear: new HashSet<byte> { 0x12 }));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Equal(new byte[] { 0x54 }, await AskAsync(raw, 0x12, ClearRequest));
        Assert.Null(await AskAsync(raw, 0x12, ReadFaults));
        Assert.Equal(Records(OtherFault), await AskAsync(raw, 0x40, ReadFaults));
    }

    [Fact]
    public async Task Busy_AnswersTheFirstRequestsWithNrc21_ThenNormally()
    {
        var busy = new Dictionary<byte, int> { [0x12] = 2 };
        await using var gw = await VirtualGateway.StartAsync(Car(busy: busy));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Equal(new byte[] { 0x7F, 0x19, 0x21 }, await AskAsync(raw, 0x12, ReadFaults));
        Assert.Equal(new byte[] { 0x7F, 0x19, 0x21 }, await AskAsync(raw, 0x12, ReadFaults));
        Assert.Equal(Records(EngineFault), await AskAsync(raw, 0x12, ReadFaults));
    }

    [Fact]
    public async Task ClearedUnits_ListsAcceptedClearsInOrder_AndExcludesRefusedOnes()
    {
        var refusals = new Dictionary<byte, byte> { [0x12] = 0x22 };
        await using var gw = await VirtualGateway.StartAsync(Car(refusals: refusals));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        Assert.Empty(gw.ClearedUnits);
        await AskAsync(raw, 0x12, ClearRequest);
        await AskAsync(raw, 0x40, ClearRequest);

        Assert.Equal(new byte[] { 0x40 }, gw.ClearedUnits);
    }
}
