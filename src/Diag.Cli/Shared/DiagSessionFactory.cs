using System.Net;
using Diag.Protocols.Transport;
using Diag.Protocols.Uds;
using Diag.Transports.Enet;

namespace Diag.Cli.Shared;

/// <summary>Opens a diagnostic session (transport + UDS client) to a gateway. The one way the CLI connects.</summary>
internal interface IDiagSessionFactory
{
    Task<DiagSession> OpenAsync(IPAddress address, int port, byte testerAddress, CancellationToken ct);
}

/// <summary>An open connection to a car and the UDS client that talks over it. Disposing closes the connection.</summary>
internal sealed class DiagSession(IDiagTransport transport, UdsClient client) : IAsyncDisposable
{
    public UdsClient Client { get; } = client;

    public ValueTask DisposeAsync() => transport.DisposeAsync();
}

/// <summary>Sessions over an ENET cable (HSFZ over TCP).</summary>
internal sealed class EnetSessionFactory : IDiagSessionFactory
{
    public async Task<DiagSession> OpenAsync(IPAddress address, int port, byte testerAddress, CancellationToken ct)
    {
        var transport = await EnetTransport.ConnectAsync(address, port, ct);
        return new DiagSession(transport, new UdsClient(transport, testerAddress));
    }
}
