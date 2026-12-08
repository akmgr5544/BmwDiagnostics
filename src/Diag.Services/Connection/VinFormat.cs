namespace Diag.Services.Connection;

/// <summary>How a VIN is shown to people: never in full.</summary>
public static class VinFormat
{
    /// <summary>The VIN as <c>WBA…1234</c> (first 3, last 4): enough to tell cars apart. A value of 7 characters or fewer is returned unchanged.</summary>
    public static string Mask(string vin) => vin.Length > 7 ? $"{vin[..3]}…{vin[^4..]}" : vin;
}
