using System.Buffers;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Diag.Protocols.Hsfz;

namespace Diag.Transports.Enet;

/// <summary>Finds F/G-series cars on the local network with an HSFZ vehicle-identification broadcast.</summary>
public static class EnetDiscovery
{
    public const int DefaultPort = 6811;

    /// <summary>Broadcasts on every operational IPv4 interface and on 255.255.255.255.</summary>
    public static Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(TimeSpan timeout, CancellationToken ct = default) =>
        DiscoverAsync(BroadcastTargets(), timeout, ct);

    /// <summary>Sends the identification request to the given endpoints and collects answers until the timeout.</summary>
    public static async Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(
        IEnumerable<IPEndPoint> targets, TimeSpan timeout, CancellationToken ct = default)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        var request = new HsfzFrame(HsfzControlWord.VehicleIdentRequest, ReadOnlyMemory<byte>.Empty).Encode();

        foreach (var target in targets)
        {
            try
            {
                await udp.SendAsync(request, target, ct);
            }
            catch (SocketException)
            {
                // An interface without a route (e.g. a disconnected adapter) must not stop the others.
            }
        }

        var found = new Dictionary<string, VehicleAnnouncement>(StringComparer.Ordinal);
        using var window = CancellationTokenSource.CreateLinkedTokenSource(ct);
        window.CancelAfter(timeout);
        while (true)
        {
            UdpReceiveResult reply;
            try
            {
                reply = await udp.ReceiveAsync(window.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException)
            {
                // e.g. ICMP port-unreachable from a target with no listener; keep listening.
                continue;
            }

            var announcement = Parse(reply);
            if (announcement is not null)
            {
                found.TryAdd(announcement.Vin, announcement);
            }
        }

        return [.. found.Values.OrderByDescending(a => IsLinkLocal(a.Address))];
    }

    private static VehicleAnnouncement? Parse(UdpReceiveResult reply)
    {
        var seq = new ReadOnlySequence<byte>(reply.Buffer);
        try
        {
            return HsfzFrame.TryDecode(ref seq, out var frame) && frame.Control == HsfzControlWord.VehicleIdentRequest
                ? VehicleAnnouncement.TryParse(frame.Payload.Span, reply.RemoteEndPoint.Address)
                : null;
        }
        catch (HsfzException)
        {
            return null;
        }
    }

    private static IEnumerable<IPEndPoint> BroadcastTargets()
    {
        var addresses = new List<IPAddress>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask is null)
                {
                    continue;
                }

                var ip = unicast.Address.GetAddressBytes();
                var mask = unicast.IPv4Mask.GetAddressBytes();
                var broadcast = new byte[4];
                for (var i = 0; i < 4; i++)
                {
                    broadcast[i] = (byte)(ip[i] | ~mask[i]);
                }

                addresses.Add(new IPAddress(broadcast));
            }
        }

        addresses.Add(IPAddress.Broadcast);
        return addresses
            .Distinct()
            .OrderByDescending(IsLinkLocal)
            .Select(a => new IPEndPoint(a, DefaultPort));
    }

    private static bool IsLinkLocal(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
    }
}
