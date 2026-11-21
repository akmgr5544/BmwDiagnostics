using System.Globalization;
using System.Net;
using System.Text;

namespace Diag.Protocols.Hsfz;

/// <summary>A car's answer to an HSFZ vehicle-identification request.</summary>
public sealed record VehicleAnnouncement(string Vin, byte GatewayAddress, string? MacAddress, IPAddress Address)
{
    private const string GatewayMarker = "DIAGADR";
    private const string MacMarker = "BMWMAC";
    private const string VinMarker = "BMWVIN";
    private const int VinLength = 17;
    private const int MacLength = 12;

    /// <summary>
    /// Parses an announcement payload of the form <c>DIAGADR&lt;decimal&gt;BMWMAC&lt;12 hex&gt;BMWVIN&lt;17 chars&gt;</c>.
    /// The MAC field is optional. Returns null when the payload is not a usable announcement.
    /// </summary>
    public static VehicleAnnouncement? TryParse(ReadOnlySpan<byte> payload, IPAddress from)
    {
        payload = payload.TrimEnd((ReadOnlySpan<byte>)[0x00, 0x0D, 0x0A, 0x20]);
        foreach (var b in payload)
        {
            if (b is < 0x20 or > 0x7E)
            {
                return null;
            }
        }

        var text = Encoding.ASCII.GetString(payload);

        var vin = ReadAfter(text, VinMarker, VinLength);
        if (vin is null || !vin.All(char.IsAsciiLetterOrDigit))
        {
            return null;
        }

        var gatewayDigits = ReadDigitsAfter(text, GatewayMarker);
        if (gatewayDigits is null
            || !byte.TryParse(gatewayDigits, NumberStyles.None, CultureInfo.InvariantCulture, out var gateway))
        {
            return null;
        }

        var mac = ReadAfter(text, MacMarker, MacLength);
        if (mac is not null && !mac.All(char.IsAsciiHexDigit))
        {
            mac = null;
        }

        return new VehicleAnnouncement(vin, gateway, mac, from);
    }

    private static string? ReadAfter(string text, string marker, int length)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var start = index + marker.Length;
        return text.Length - start >= length ? text.Substring(start, length) : null;
    }

    private static string? ReadDigitsAfter(string text, string marker)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var start = index + marker.Length;
        var end = start;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        return end > start ? text[start..end] : null;
    }
}
