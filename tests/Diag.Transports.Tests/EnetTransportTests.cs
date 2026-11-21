using System.Net;
using System.Net.Sockets;
using System.Text;
using Diag.Protocols.Hsfz;
using Diag.Simulator;
using Diag.Transports.Enet;

namespace Diag.Transports.Tests;

public class EnetTransportTests
{
    private static readonly byte[] ReadVin = [0x22, 0xF1, 0x90];

    private static CancellationToken Timeout() => new CancellationTokenSource(TimeSpan.FromSeconds(3)).Token;

    [Fact]
    public async Task SendReadVin_ReceiveReturnsDiagnosticFromGateway_SkippingAck()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());
        await using var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gw.TcpPort);

        await transport.SendAsync(0xF4, 0x10, ReadVin, Timeout());
        var message = await transport.ReceiveAsync(Timeout());

        Assert.Equal(0x10, message.Source);
        Assert.Equal(0xF4, message.Target);
        Assert.Equal(0x62, message.Data.Span[0]);
        Assert.Equal(VirtualGatewayTests.FakeVin, Encoding.ASCII.GetString(message.Data[3..].Span));
    }

    [Fact]
    public async Task AliveCheckBeforeResponse_IsSkipped()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());
        gw.SendAliveCheckBeforeResponse = true;
        await using var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gw.TcpPort);

        await transport.SendAsync(0xF4, 0x10, ReadVin, Timeout());
        var message = await transport.ReceiveAsync(Timeout());

        Assert.Equal(0x62, message.Data.Span[0]);
    }

    [Fact]
    public async Task UnknownTarget_ThrowsHsfzExceptionWithControl0x43()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());
        await using var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gw.TcpPort);

        await transport.SendAsync(0xF4, 0x77, ReadVin, Timeout());
        var ex = await Assert.ThrowsAsync<HsfzException>(() => transport.ReceiveAsync(Timeout()));

        Assert.Equal(HsfzControlWord.IncorrectDestinationAddress, ex.Control);
        Assert.Contains("0x77", ex.Message);
    }

    [Fact]
    public async Task ConnectToClosedPort_ThrowsHsfzExceptionWithReadableMessage()
    {
        var port = UnusedTcpPort();

        var ex = await Assert.ThrowsAsync<HsfzException>(() => EnetTransport.ConnectAsync(IPAddress.Loopback, port));

        Assert.StartsWith("Could not connect to the car's gateway", ex.Message);
    }

    [Fact]
    public async Task Dispose_ThenReceive_ThrowsObjectDisposedException()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());
        var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gw.TcpPort);
        await transport.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => transport.ReceiveAsync(Timeout()));
    }

    [Fact]
    public async Task UdsClientOverEnet_ReadsVinFromVirtualGateway_WithResponsePending2()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car(pending: 2));
        await using var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, gw.TcpPort);
        var client = new Diag.Protocols.Uds.UdsClient(transport);

        var vin = await client.ReadVinAsync(0x10, Timeout());

        Assert.Equal(VirtualGatewayTests.FakeVin, vin);
    }

    internal static int UnusedTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
