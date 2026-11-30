using System.Net;
using System.Net.Sockets;
using System.Text;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Simulator;

namespace Diag.Transports.Tests;

public class VirtualGatewayTests
{
    internal const string FakeVin = "WBA00000000000001";

    internal static VirtualCar Car(int pending = 0) => new(
        FakeVin,
        0x10,
        new Dictionary<(byte Ecu, ushort Did), byte[]> { [(0x12, 0x1234)] = [0xAB] },
        pending);

    [Fact]
    public async Task ReadVin_ReturnsAckThenPositiveResponseWithVin()
    {
        await using var gw = await VirtualGateway.StartAsync(Car());
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x10, [0x22, 0xF1, 0x90]));
        var ack = await raw.ReadAsync();
        var response = await raw.ReadAsync();

        Assert.Equal(HsfzControlWord.Ack, ack.Control);
        Assert.Equal(new byte[] { 0x22, 0xF1, 0x90 }, ack.UdsData.ToArray());
        Assert.Equal(HsfzControlWord.Diagnostic, response.Control);
        Assert.Equal(0x10, response.Source);
        Assert.Equal(0xF4, response.Target);
        Assert.Equal(new byte[] { 0x62, 0xF1, 0x90 }, response.UdsData[..3].ToArray());
        Assert.Equal(FakeVin, Encoding.ASCII.GetString(response.UdsData[3..].Span));
    }

    [Fact]
    public async Task UnknownDid_ReturnsNrc31()
    {
        await using var gw = await VirtualGateway.StartAsync(Car());
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x10, [0x22, 0xAA, 0xBB]));
        await raw.ReadAsync();
        var response = await raw.ReadAsync();

        Assert.Equal(new byte[] { 0x7F, 0x22, 0x31 }, response.UdsData.ToArray());
    }

    [Fact]
    public async Task UnknownTarget_ReturnsIncorrectDestinationAddress()
    {
        await using var gw = await VirtualGateway.StartAsync(Car());
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x77, [0x22, 0xF1, 0x90]));
        var response = await raw.ReadAsync();

        Assert.Equal(HsfzControlWord.IncorrectDestinationAddress, response.Control);
    }

    [Fact]
    public async Task ResponsePendingCount2_SendsTwo78sBeforeAnswer()
    {
        await using var gw = await VirtualGateway.StartAsync(Car(pending: 2));
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x12, [0x22, 0x12, 0x34]));
        await raw.ReadAsync(); // ack
        var first = await raw.ReadAsync();
        var second = await raw.ReadAsync();
        var answer = await raw.ReadAsync();

        Assert.Equal(new byte[] { 0x7F, 0x22, 0x78 }, first.UdsData.ToArray());
        Assert.Equal(new byte[] { 0x7F, 0x22, 0x78 }, second.UdsData.ToArray());
        Assert.Equal(new byte[] { 0x62, 0x12, 0x34, 0xAB }, answer.UdsData.ToArray());
        Assert.Equal(0x12, answer.Source);
    }

    private static VirtualCar CarWithFaults() => new(
        FakeVin,
        0x10,
        new Dictionary<(byte Ecu, ushort Did), byte[]>(),
        Dtcs: new Dictionary<byte, IReadOnlyList<DtcRecord>>
        {
            [0x12] =
            [
                new DtcRecord(0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed),
                new DtcRecord(0x801C20, DtcStatus.Confirmed),
            ],
        },
        SilentEcus: new HashSet<byte> { 0x40 });

    private static async Task<byte[]> ReadDtcAnswerAsync(VirtualGateway gw, byte ecu, byte mask)
    {
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);
        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, ecu, [0x19, 0x02, mask]));
        var ack = await raw.ReadAsync();
        Assert.Equal(HsfzControlWord.Ack, ack.Control);
        var response = await raw.ReadAsync();
        Assert.Equal(ecu, response.Source);
        return response.UdsData.ToArray();
    }

    [Fact]
    public async Task ReadDtcs_EcuWithTwoCodes_ReturnsBothRecords()
    {
        await using var gw = await VirtualGateway.StartAsync(CarWithFaults());

        var answer = await ReadDtcAnswerAsync(gw, 0x12, 0xFF);

        Assert.Equal(
            new byte[] { 0x59, 0x02, 0xFF, 0x12, 0xA4, 0xB1, 0x09, 0x80, 0x1C, 0x20, 0x08 },
            answer);
    }

    [Fact]
    public async Task ReadDtcs_MaskFiltersRecords()
    {
        await using var gw = await VirtualGateway.StartAsync(CarWithFaults());

        var answer = await ReadDtcAnswerAsync(gw, 0x12, 0x01);

        Assert.Equal(new byte[] { 0x59, 0x02, 0xFF, 0x12, 0xA4, 0xB1, 0x09 }, answer);
    }

    [Fact]
    public async Task ReadDtcs_KnownEcuWithoutDtcs_ReturnsEmptyList()
    {
        await using var gw = await VirtualGateway.StartAsync(CarWithFaults());

        var answer = await ReadDtcAnswerAsync(gw, 0x10, 0xFF);

        Assert.Equal(new byte[] { 0x59, 0x02, 0xFF }, answer);
    }

    [Fact]
    public async Task SilentEcu_SendsAckButNoResponse()
    {
        await using var gw = await VirtualGateway.StartAsync(CarWithFaults());
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x40, [0x19, 0x02, 0xFF]));
        var ack = await raw.ReadAsync();

        Assert.Equal(HsfzControlWord.Ack, ack.Control);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => raw.ReadAsync(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public async Task ExistingCarWithoutDtcs_StillServesVin()
    {
        var plan01Car = new VirtualCar(FakeVin, 0x10, new Dictionary<(byte Ecu, ushort Did), byte[]>());
        await using var gw = await VirtualGateway.StartAsync(plan01Car);
        await using var raw = await RawHsfz.ConnectAsync(gw.TcpPort);

        await raw.SendAsync(HsfzFrame.Diagnostic(0xF4, 0x10, [0x22, 0xF1, 0x90]));
        await raw.ReadAsync(); // ack
        var response = await raw.ReadAsync();

        Assert.Equal(new byte[] { 0x62, 0xF1, 0x90 }, response.UdsData[..3].ToArray());
        Assert.Equal(FakeVin, Encoding.ASCII.GetString(response.UdsData[3..].Span));
    }

    [Fact]
    public async Task UdpIdentRequest_ReturnsAnnouncementContainingVin()
    {
        await using var gw = await VirtualGateway.StartAsync(Car());
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

        var request = new HsfzFrame(HsfzControlWord.VehicleIdentRequest, ReadOnlyMemory<byte>.Empty).Encode();
        await udp.SendAsync(request, new IPEndPoint(IPAddress.Loopback, gw.UdpPort));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var reply = await udp.ReceiveAsync(cts.Token);

        var text = Encoding.ASCII.GetString(reply.Buffer.AsSpan(HsfzFrame.HeaderLength));
        Assert.Contains("BMWVIN" + FakeVin, text);
        Assert.StartsWith("DIAGADR10", text); // hex, as the real gateway sends it
    }
}
