namespace Diag.Protocols.Transport;

/// <summary>A connection to a car that carries diagnostic messages (ENET today; K+DCAN and DoIP later).</summary>
public interface IDiagTransport : IAsyncDisposable
{
    Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct);

    /// <summary>Returns the next diagnostic message, skipping connection-level housekeeping.</summary>
    Task<DiagMessage> ReceiveAsync(CancellationToken ct);
}
