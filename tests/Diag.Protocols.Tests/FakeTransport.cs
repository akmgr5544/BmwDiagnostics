using System.Threading.Channels;
using Diag.Protocols.Transport;

namespace Diag.Protocols.Tests;

/// <summary>In-memory transport: each sent request is answered with a scripted list of (delay, message).</summary>
internal sealed class FakeTransport : IDiagTransport
{
    private readonly Channel<DiagMessage> _inbox = Channel.CreateUnbounded<DiagMessage>();
    private readonly Queue<IReadOnlyList<(TimeSpan Delay, DiagMessage Message)>> _scripts = new();

    public List<DiagMessage> Sent { get; } = [];

    public void OnNextRequest(params (TimeSpan Delay, DiagMessage Message)[] replies) => _scripts.Enqueue(replies);

    public Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        Sent.Add(new DiagMessage(source, target, data.ToArray()));
        if (_scripts.TryDequeue(out var replies))
        {
            _ = Task.Run(async () =>
            {
                foreach (var (delay, message) in replies)
                {
                    await Task.Delay(delay);
                    await _inbox.Writer.WriteAsync(message);
                }
            });
        }

        return Task.CompletedTask;
    }

    public async Task<DiagMessage> ReceiveAsync(CancellationToken ct) => await _inbox.Reader.ReadAsync(ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static (TimeSpan, DiagMessage) Reply(byte from, params byte[] data) =>
        (TimeSpan.Zero, new DiagMessage(from, 0xF4, data));

    public static (TimeSpan, DiagMessage) Reply(TimeSpan delay, byte from, params byte[] data) =>
        (delay, new DiagMessage(from, 0xF4, data));
}
