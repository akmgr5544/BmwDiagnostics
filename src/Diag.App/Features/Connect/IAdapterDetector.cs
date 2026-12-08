using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Diag.App.Features.Connect;

/// <summary>Finds the Ethernet adapter the car's cable is plugged into.</summary>
public interface IAdapterDetector
{
    /// <summary>The adapter's name, or null when no Ethernet adapter is up.</summary>
    string? DetectAdapterName();
}

/// <summary>
/// The real detector: an Ethernet network interface that is up and is not loopback, preferring one with a link-local
/// (169.254.x.x) address, which is what a car on the cable gives. .NET gives the system name (like <c>en8</c>), not the
/// marketing name from System Settings.
/// </summary>
public sealed class AdapterDetector : IAdapterDetector
{
    public string? DetectAdapterName()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                .ToList();
            var linkLocal = candidates.FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a =>
                a.Address.AddressFamily == AddressFamily.InterNetwork && a.Address.GetAddressBytes() is [169, 254, ..]));
            return (linkLocal ?? candidates.FirstOrDefault())?.Name;
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }
}
