using Diag.Protocols.Transport;

namespace Diag.Services.Tests.Support;

/// <summary>A transport that counts what is sent and never answers, for tests that only need a <c>UdsClient</c> object.</summary>
internal sealed class NullTransport : IDiagTransport
{
    public int SendCount { get; private set; }

    public Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        SendCount++;
        return Task.CompletedTask;
    }

    public async Task<DiagMessage> ReceiveAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("Unreachable.");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
