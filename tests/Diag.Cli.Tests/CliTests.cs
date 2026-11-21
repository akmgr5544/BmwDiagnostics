using System.Net;
using System.Net.Sockets;
using Diag.Cli;

namespace Diag.Cli.Tests;

public class CliTests
{
    private const string NoCarMessage = "No car found: is the ignition on? Is the cable in the OBD port under the dashboard?";

    private static async Task<(int Exit, string Out, string Err)> Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await Program.RunAsync(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Vin_Sim_PrintsFakeVin_ExitCode0()
    {
        var (exit, output, _) = await Run("vin", "--sim");

        Assert.Equal(0, exit);
        Assert.Contains("VIN: WBA00000000000001", output);
    }

    [Fact]
    public async Task Discover_Sim_PrintsFoundLine()
    {
        var (exit, output, _) = await Run("discover", "--sim");

        Assert.Equal(0, exit);
        Assert.Contains("Found car VIN WBA00000000000001 at 127.0.0.1 (gateway 0x10)", output);
    }

    [Fact]
    public async Task Vin_ClosedPort_PrintsConnectMessage_ExitCode3()
    {
        var (exit, _, error) = await Run("vin", "--host", "127.0.0.1", "--port", UnusedTcpPort().ToString());

        Assert.Equal(3, exit);
        Assert.Contains("Could not connect to the car's gateway", error);
    }

    [Fact]
    public async Task Discover_NothingFound_PrintsNoCarMessage_ExitCode2()
    {
        var (exit, _, error) = await Run("discover", "--timeout", "0.3", "--targets", $"127.0.0.1:{UnusedUdpPort()}");

        Assert.Equal(2, exit);
        Assert.Contains(NoCarMessage, error);
    }

    private static int UnusedTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static int UnusedUdpPort()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
    }
}
