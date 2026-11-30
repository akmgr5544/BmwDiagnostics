using System.Net;
using System.Net.Sockets;

namespace Diag.Cli.Tests.Support;

/// <summary>Loopback ports that nothing listens on (best effort: the OS could reuse one before the test does).</summary>
internal static class FreePorts
{
    public static int Tcp()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static int Udp()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
    }
}
