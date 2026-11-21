using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Diag.Simulator;
using Diag.Transports.Enet;

namespace Diag.Transports.Tests;

public class EnetDiscoveryTests
{
    [Fact]
    public async Task DiscoverUnicast_Simulator_ReturnsOneVehicleWithVin()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());

        var found = await EnetDiscovery.DiscoverAsync(
            [new IPEndPoint(IPAddress.Loopback, gw.UdpPort)], TimeSpan.FromMilliseconds(500));

        var car = Assert.Single(found);
        Assert.Equal(VirtualGatewayTests.FakeVin, car.Vin);
        Assert.Equal(0x10, car.GatewayAddress);
        Assert.Equal(IPAddress.Loopback, car.Address);
    }

    [Fact]
    public async Task DiscoverUnicast_NoResponder_ReturnsEmptyWithinTimeout()
    {
        var stopwatch = Stopwatch.StartNew();

        var found = await EnetDiscovery.DiscoverAsync(
            [new IPEndPoint(IPAddress.Loopback, UnusedUdpPort())], TimeSpan.FromMilliseconds(300));

        Assert.Empty(found);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task DiscoverUnicast_TwoAnswersSameVin_ReturnsOne()
    {
        await using var gw = await VirtualGateway.StartAsync(VirtualGatewayTests.Car());
        var target = new IPEndPoint(IPAddress.Loopback, gw.UdpPort);

        var found = await EnetDiscovery.DiscoverAsync([target, target], TimeSpan.FromMilliseconds(500));

        Assert.Single(found);
    }

    [Fact]
    public async Task GarbageReply_IsIgnored()
    {
        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)responder.Client.LocalEndPoint!).Port;
        var echo = Task.Run(async () =>
        {
            var request = await responder.ReceiveAsync();
            await responder.SendAsync(Encoding.ASCII.GetBytes("hello"), request.RemoteEndPoint);
        });

        var found = await EnetDiscovery.DiscoverAsync(
            [new IPEndPoint(IPAddress.Loopback, port)], TimeSpan.FromMilliseconds(500));

        await echo;
        Assert.Empty(found);
    }

    private static int UnusedUdpPort()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
    }
}
