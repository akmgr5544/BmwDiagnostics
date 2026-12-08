using Diag.Services.Connection;

namespace Diag.Services.Tests.Connection;

public class VinFormatTests
{
    [Fact]
    public void Mask_Full17CharVin_ShowsFirst3AndLast4() =>
        Assert.Equal("WBA…0001", VinFormat.Mask("WBA00000000000001"));

    [Fact]
    public void Mask_ShortValue_IsReturnedUnchanged() => Assert.Equal("ABC1234", VinFormat.Mask("ABC1234"));

    [Fact]
    public void Mask_NeverContainsTheMiddleOfTheVin()
    {
        const string vin = "WBA12345678901234";

        var masked = VinFormat.Mask(vin);

        Assert.DoesNotContain(vin[3..13], masked);
        Assert.DoesNotContain(vin, masked);
    }
}
