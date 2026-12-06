using System.Security.Cryptography;
using System.Text;

namespace Diag.Services.Storage;

/// <summary>Where each car's data file lives.</summary>
public static class CarStorePaths
{
    /// <summary>
    /// <c>&lt;dataDir&gt;/cars/&lt;32 hex characters&gt;.sqlite</c>. The name is a hash of the full upper-case VIN, so two
    /// cars can never share a file and the file name does not reveal the VIN.
    /// </summary>
    public static string FileFor(string dataDir, string vin)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(vin.Trim().ToUpperInvariant()));
        return Path.Combine(dataDir, "cars", Convert.ToHexStringLower(hash)[..32] + ".sqlite");
    }
}
