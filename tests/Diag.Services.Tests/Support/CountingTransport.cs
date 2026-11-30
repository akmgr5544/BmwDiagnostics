using System.Collections.Concurrent;
using Diag.Protocols.Transport;

namespace Diag.Services.Tests.Support;

/// <summary>Wraps a real transport and records every target a request was sent to, in order.</summary>
internal sealed class CountingTransport(IDiagTransport inner) : IDiagTransport
{
    private readonly ConcurrentQueue<byte> _targets = new();

    public IReadOnlyList<byte> Targets => [.. _targets];

    public Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        _targets.Enqueue(target);
        return inner.SendAsync(source, target, data, ct);
    }

    public Task<DiagMessage> ReceiveAsync(CancellationToken ct) => inner.ReceiveAsync(ct);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
