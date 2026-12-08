using System.Net;
using Diag.Services.Connection;
using Diag.Transports.Enet;

namespace Diag.App.Tests.Support;

/// <summary>Opens real ENET sessions, but to a simulator's port instead of the car's fixed 6801.</summary>
internal sealed class PortRedirectingSessionFactory(int port) : IDiagSessionFactory
{
    public Task<DiagSession> OpenAsync(IPAddress address, int ignoredPort, byte testerAddress, CancellationToken ct) =>
        new EnetSessionFactory().OpenAsync(address, port, testerAddress, ct);
}
