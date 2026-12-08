using System.Net.Sockets;
using Diag.Protocols.Hsfz;
using Diag.Transports.Enet;

namespace Diag.App.Features.Connect;

/// <summary>Looks for cars on the cable.</summary>
public interface ICarFinder
{
    Task<IReadOnlyList<VehicleAnnouncement>> FindAsync(TimeSpan timeout, CancellationToken ct);
}

/// <summary>The real finder: the ENET discovery broadcast. A socket error (for example, no permission to use the local network) counts as "no car found".</summary>
public sealed class CarFinder : ICarFinder
{
    public async Task<IReadOnlyList<VehicleAnnouncement>> FindAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            return await EnetDiscovery.DiscoverAsync(timeout, ct);
        }
        catch (SocketException)
        {
            return [];
        }
    }
}
