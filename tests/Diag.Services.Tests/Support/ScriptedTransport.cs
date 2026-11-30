using System.Threading.Channels;
using Diag.Protocols.Transport;

namespace Diag.Services.Tests.Support;

/// <summary>
/// In-memory transport: every request is answered immediately by <paramref name="answer"/>
/// (target, request) → UDS reply from that target, or null for no answer. <see cref="OnSend"/> runs before the answer is queued.
/// </summary>
internal sealed class ScriptedTransport(Func<byte, byte[], byte[]?> answer) : IDiagTransport
{
    private readonly Channel<DiagMessage> _inbox = Channel.CreateUnbounded<DiagMessage>();

    public Action<byte>? OnSend { get; init; }

    public Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        OnSend?.Invoke(target);
        if (answer(target, data.ToArray()) is { } reply)
        {
            _inbox.Writer.TryWrite(new DiagMessage(target, source, reply));
        }

        return Task.CompletedTask;
    }

    public async Task<DiagMessage> ReceiveAsync(CancellationToken ct) => await _inbox.Reader.ReadAsync(ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
