using System.Net;
using System.Text;
using Diag.Protocols.Hsfz;

namespace Diag.Protocols.Tests;

public class VehicleAnnouncementTests
{
    private static readonly IPAddress From = IPAddress.Parse("169.254.1.2");

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    [Fact]
    public void TryParse_FullAnnouncement_ReturnsVinGatewayAndMac()
    {
        var result = VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWMAC001A37112233BMWVINWBA00000000000001"), From);

        Assert.NotNull(result);
        Assert.Equal("WBA00000000000001", result.Vin);
        Assert.Equal(0x10, result.GatewayAddress);
        Assert.Equal("001A37112233", result.MacAddress);
        Assert.Equal(From, result.Address);
    }

    [Fact]
    public void TryParse_GatewayAddressIsHex_AsSentByAnF36()
    {
        // Real F36 gateway (2026-11-30): "DIAGADR10" and the gateway answers at 0x10, not 0x0A. VIN and MAC here are fake.
        var result = VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWMAC001A37000000BMWVINWBA00000000000001"), From);

        Assert.NotNull(result);
        Assert.Equal(0x10, result.GatewayAddress);
    }

    [Fact]
    public void TryParse_HexLettersInGatewayAddress_AreRead()
    {
        var result = VehicleAnnouncement.TryParse(Ascii("DIAGADR5EBMWVINWBA00000000000001"), From);

        Assert.NotNull(result);
        Assert.Equal(0x5E, result.GatewayAddress);
    }

    [Fact]
    public void TryParse_GatewayAddressWithoutDigits_ReturnsNull()
    {
        Assert.Null(VehicleAnnouncement.TryParse(Ascii("DIAGADRBMWVINWBA00000000000001"), From));
    }

    [Fact]
    public void TryParse_WithoutMac_StillReturnsVin()
    {
        var result = VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWVINWBA00000000000001"), From);

        Assert.NotNull(result);
        Assert.Equal("WBA00000000000001", result.Vin);
        Assert.Null(result.MacAddress);
    }

    [Fact]
    public void TryParse_MissingVin_ReturnsNull()
    {
        Assert.Null(VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWMAC001A37112233"), From));
    }

    [Fact]
    public void TryParse_VinShorterThan17_ReturnsNull()
    {
        Assert.Null(VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWVINWBA0000"), From));
    }

    [Fact]
    public void TryParse_NonAsciiGarbage_ReturnsNull()
    {
        Assert.Null(VehicleAnnouncement.TryParse([0xFF, 0x00, 0x13, 0x80, 0x41], From));
    }

    [Fact]
    public void TryParse_TrailingNulAndLineEnd_StillParses()
    {
        var result = VehicleAnnouncement.TryParse(Ascii("DIAGADR10BMWVINWBA00000000000001\0\r\n"), From);

        Assert.NotNull(result);
        Assert.Equal("WBA00000000000001", result.Vin);
    }
}
