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
    private const int MaxGatewayDigits = 2;
    private const string NextMarkerPrefix = "BMW";

    /// <summary>
    /// Parses an announcement payload of the form <c>DIAGADR&lt;2 hex&gt;BMWMAC&lt;12 hex&gt;BMWVIN&lt;17 chars&gt;</c>.
    /// The gateway address is hex: a real F36 sends <c>DIAGADR10</c> and answers at 0x10.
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

        var gatewayDigits = ReadHexAfter(text, GatewayMarker, MaxGatewayDigits);
        if (gatewayDigits is null
            || !byte.TryParse(gatewayDigits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var gateway))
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

    /// <summary>
    /// Reads up to <paramref name="maxDigits"/> hex digits after the marker. Bounded on purpose: the next marker
    /// (<c>BMWMAC</c>, <c>BMWVIN</c>) starts with 'B', itself a hex digit.
    /// </summary>
    private static string? ReadHexAfter(string text, string marker, int maxDigits)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        var start = index + marker.Length;
        var end = start;
        while (end < text.Length
            && end - start < maxDigits
            && char.IsAsciiHexDigit(text[end])
            && string.CompareOrdinal(text, end, NextMarkerPrefix, 0, NextMarkerPrefix.Length) != 0)
        {
            end++;
        }

        return end > start ? text[start..end] : null;
    }
}
