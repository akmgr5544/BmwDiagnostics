using System.Buffers;
using System.Net.Sockets;
using Diag.Protocols.Hsfz;

namespace Diag.Transports.Tests;

/// <summary>Minimal raw HSFZ client for exercising the simulator without the production transport.</summary>
internal sealed class RawHsfz : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private byte[] _pending = [];

    private RawHsfz(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
    }

    public static async Task<RawHsfz> ConnectAsync(int port)
    {
        var client = new TcpClient();
        await client.ConnectAsync(System.Net.IPAddress.Loopback, port);
        return new RawHsfz(client);
    }

    public Task SendAsync(HsfzFrame frame) => _stream.WriteAsync(frame.Encode()).AsTask();

    public Task<HsfzFrame> ReadAsync() => ReadAsync(TimeSpan.FromSeconds(3));

    /// <summary>Reads the next frame; throws <see cref="OperationCanceledException"/> if none arrives in time.</summary>
    public async Task<HsfzFrame> ReadAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var chunk = new byte[4096];
        while (true)
        {
            var seq = new ReadOnlySequence<byte>(_pending);
            if (HsfzFrame.TryDecode(ref seq, out var frame))
            {
                _pending = seq.ToArray();
                return frame;
            }

            var read = await _stream.ReadAsync(chunk, cts.Token);
            if (read == 0)
            {
                throw new IOException("Simulator closed the connection.");
            }

            _pending = [.. _pending, .. chunk.AsSpan(0, read)];
        }
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}
