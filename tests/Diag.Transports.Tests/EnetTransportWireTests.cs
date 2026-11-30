using System.Net;
using System.Net.Sockets;
using Diag.Protocols.Hsfz;
using Diag.Transports.Enet;

namespace Diag.Transports.Tests;

/// <summary>EnetTransport against a scripted raw TCP "gateway", to control exactly how bytes arrive.</summary>
public class EnetTransportWireTests
{
    private static CancellationToken Timeout() => new CancellationTokenSource(TimeSpan.FromSeconds(3)).Token;

    private static async Task<(EnetTransport Transport, Task Server)> ConnectToScript(Func<NetworkStream, TcpClient, Task> script)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            listener.Stop();
            await script(client.GetStream(), client);
        });
        var transport = await EnetTransport.ConnectAsync(IPAddress.Loopback, port);
        return (transport, server);
    }

    private static byte[] Answer(byte last) => HsfzFrame.Diagnostic(0x10, 0xF4, [0x62, 0xF1, last]).Encode();

    [Fact]
    public async Task FrameArrivingOneByteAtATime_IsReassembled()
    {
        var (transport, server) = await ConnectToScript(async (stream, _) =>
        {
            foreach (var b in Answer(0x90))
            {
                await stream.WriteAsync(new[] { b });
                await stream.FlushAsync();
                await Task.Delay(5);
            }
        });
        await using var _ = transport;

        var message = await transport.ReceiveAsync(Timeout());

        Assert.Equal(new byte[] { 0x62, 0xF1, 0x90 }, message.Data.ToArray());
        await server;
    }

    [Fact]
    public async Task TwoFramesInOneWrite_AreBothReturnedInOrder()
    {
        var (transport, server) = await ConnectToScript(async (stream, _) =>
            await stream.WriteAsync((byte[])[.. Answer(0x01), .. Answer(0x02)]));
        await using var _ = transport;

        var first = await transport.ReceiveAsync(Timeout());
        var second = await transport.ReceiveAsync(Timeout());

        Assert.Equal(0x01, first.Data.Span[2]);
        Assert.Equal(0x02, second.Data.Span[2]);
        await server;
    }

    [Fact]
    public async Task DiagnosticFrameWithoutAddresses_ThrowsHsfzIncorrectFormat()
    {
        var (transport, server) = await ConnectToScript(async (stream, _) =>
            await stream.WriteAsync(new byte[] { 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x10 }));
        await using var _ = transport;

        var ex = await Assert.ThrowsAsync<HsfzException>(() => transport.ReceiveAsync(Timeout()));

        Assert.Equal(HsfzControlWord.IncorrectFormat, ex.Control);
        await server;
    }

    [Fact]
    public async Task ConnectionResetByCar_ThrowsHsfzConnectionLost()
    {
        // Reset only after the client has finished connecting: resetting straight after accept could reach the client
        // while its ConnectAsync was still running, so under load it failed with "Could not connect" instead.
        var clientConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, server) = await ConnectToScript(async (_, client) =>
        {
            await clientConnected.Task;
            client.Client.LingerState = new LingerOption(true, 0);
            client.Client.Close();
        });
        await using var _ = transport;
        clientConnected.SetResult();
        await server;

        var ex = await Assert.ThrowsAsync<HsfzException>(async () =>
        {
            await transport.SendAsync(0xF4, 0x10, new byte[] { 0x22, 0xF1, 0x90 }, Timeout());
            await transport.ReceiveAsync(Timeout());
        });

        Assert.Contains("connection to the car", ex.Message);
    }
}
