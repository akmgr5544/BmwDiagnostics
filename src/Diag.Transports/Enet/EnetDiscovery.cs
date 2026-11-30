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

    /// <summary>macOS <c>IP_BOUND_IF</c>: pins a socket to one interface, so a broadcast can't leave on another one.</summary>
    private const int MacOsIpBoundIf = 25;

    /// <summary>IPPROTO_IP.</summary>
    private const int IpProtocolLevel = 0;

    /// <summary>
    /// Broadcasts on every operational IPv4 interface, each from its own socket bound to that interface.
    /// One shared socket is not enough: on a real F36 with Wi-Fi on, macOS sent the 169.254.255.255 broadcast
    /// out of Wi-Fi and the car never saw it.
    /// </summary>
    public static Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(TimeSpan timeout, CancellationToken ct = default) =>
        DiscoverOnInterfacesAsync(LocalInterfaces(), DefaultPort, timeout, ct);

    /// <summary>Sends the identification request to each interface's broadcast address from a socket pinned to it.</summary>
    public static async Task<IReadOnlyList<VehicleAnnouncement>> DiscoverOnInterfacesAsync(
        IEnumerable<DiscoveryInterface> interfaces, int port, TimeSpan timeout, CancellationToken ct = default)
    {
        var sockets = new List<UdpClient>();
        try
        {
            foreach (var nic in interfaces)
            {
                var udp = TryOpenOn(nic);
                if (udp is null)
                {
                    continue;
                }

                sockets.Add(udp);
                await SendQuietlyAsync(udp, new IPEndPoint(nic.Broadcast, port), ct);
                if (!nic.Broadcast.Equals(IPAddress.Broadcast) && !IPAddress.IsLoopback(nic.Address))
                {
                    await SendQuietlyAsync(udp, new IPEndPoint(IPAddress.Broadcast, port), ct);
                }
            }

            return await CollectAsync(sockets, timeout, ct);
        }
        finally
        {
            foreach (var udp in sockets)
            {
                udp.Dispose();
            }
        }
    }

    /// <summary>Sends the identification request to the given endpoints and collects answers until the timeout.</summary>
    public static async Task<IReadOnlyList<VehicleAnnouncement>> DiscoverAsync(
        IEnumerable<IPEndPoint> targets, TimeSpan timeout, CancellationToken ct = default)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        foreach (var target in targets)
        {
            await SendQuietlyAsync(udp, target, ct);
        }

        return await CollectAsync([udp], timeout, ct);
    }

    /// <summary>The usable IPv4 interfaces (not loopback), link-local (ENET) first.</summary>
    public static IReadOnlyList<DiscoveryInterface> LocalInterfaces()
    {
        var result = new List<DiscoveryInterface>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var properties = nic.GetIPProperties();
            var index = properties.GetIPv4Properties()?.Index ?? 0;
            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && unicast.IPv4Mask is not null)
                {
                    result.Add(DiscoveryInterface.FromAddress(nic.Name, index, unicast.Address, unicast.IPv4Mask));
                }
            }
        }

        return [.. result.OrderByDescending(i => i.IsLinkLocal)];
    }

    /// <summary>A broadcast socket bound to the interface's address and, on macOS, pinned to the interface; null if unusable.</summary>
    private static UdpClient? TryOpenOn(DiscoveryInterface nic)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        try
        {
            if (OperatingSystem.IsMacOS() && nic.Index > 0)
            {
                PinToInterface(socket, nic.Index);
            }

            socket.Bind(new IPEndPoint(nic.Address, 0));
            return new UdpClient { Client = socket };
        }
        catch (SocketException)
        {
            // An interface that went away, or an address this machine doesn't have: the others still run.
            socket.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Sets macOS IP_BOUND_IF. It must go through <see cref="Socket.SetRawSocketOption"/>: the managed
    /// <c>SetSocketOption</c> rejects option 25 with "Operation not supported". If it still fails, the socket keeps
    /// its address binding, which is better than dropping the interface.
    /// </summary>
    private static void PinToInterface(Socket socket, int interfaceIndex)
    {
        try
        {
            socket.SetRawSocketOption(IpProtocolLevel, MacOsIpBoundIf, BitConverter.GetBytes(interfaceIndex));
        }
        catch (SocketException)
        {
        }
    }

    private static async Task SendQuietlyAsync(UdpClient udp, IPEndPoint target, CancellationToken ct)
    {
        var request = new HsfzFrame(HsfzControlWord.VehicleIdentRequest, ReadOnlyMemory<byte>.Empty).Encode();
        try
        {
            await udp.SendAsync(request, target, ct);
        }
        catch (SocketException)
        {
            // An interface without a route (e.g. a disconnected adapter) must not stop the others.
        }
    }

    private static async Task<IReadOnlyList<VehicleAnnouncement>> CollectAsync(
        IReadOnlyList<UdpClient> sockets, TimeSpan timeout, CancellationToken ct)
    {
        var found = new Dictionary<string, VehicleAnnouncement>(StringComparer.Ordinal);
        using var window = CancellationTokenSource.CreateLinkedTokenSource(ct);
        window.CancelAfter(timeout);
        await Task.WhenAll(sockets.Select(udp => ReceiveUntilCancelledAsync(udp, found, window.Token)));
        ct.ThrowIfCancellationRequested();
        lock (found)
        {
            return [.. found.Values.OrderByDescending(a => a.Address.GetAddressBytes() is [169, 254, _, _])];
        }
    }

    private static async Task ReceiveUntilCancelledAsync(
        UdpClient udp, Dictionary<string, VehicleAnnouncement> found, CancellationToken window)
    {
        while (!window.IsCancellationRequested)
        {
            UdpReceiveResult reply;
            try
            {
                reply = await udp.ReceiveAsync(window);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                // e.g. ICMP port-unreachable from a target with no listener; keep listening.
                continue;
            }

            if (Parse(reply) is { } announcement)
            {
                lock (found)
                {
                    found.TryAdd(announcement.Vin, announcement);
                }
            }
        }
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
}
