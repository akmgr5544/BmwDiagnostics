using System.Net;

namespace Diag.Transports.Enet;

/// <summary>An IPv4 network interface that discovery broadcasts on, with its own socket.</summary>
/// <param name="Index">The OS interface index (used on macOS to pin the socket to this interface).</param>
public sealed record DiscoveryInterface(string Name, int Index, IPAddress Address, IPAddress Broadcast)
{
    /// <summary>True for 169.254.x.x, the self-assigned address an ENET cable link gets.</summary>
    public bool IsLinkLocal => Address.GetAddressBytes() is [169, 254, _, _];

    public static DiscoveryInterface FromAddress(string name, int index, IPAddress address, IPAddress mask)
    {
        var ip = address.GetAddressBytes();
        var maskBytes = mask.GetAddressBytes();
        var broadcast = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            broadcast[i] = (byte)(ip[i] | ~maskBytes[i]);
        }

        return new DiscoveryInterface(name, index, address, new IPAddress(broadcast));
    }
}
