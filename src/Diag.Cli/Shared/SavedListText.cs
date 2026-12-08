using Diag.Services.Connection;

namespace Diag.Cli.Shared;

/// <summary>Wording for saved fault lists, so every command says "1 saved fault list" and "2 saved fault lists" the same way.</summary>
internal static class SavedListText
{
    public static string Count(int count) => count == 1 ? "1 saved fault list" : $"{count} saved fault lists";

    /// <summary>The VIN as <c>WBA…1234</c>: enough to tell cars apart without printing the whole VIN.</summary>
    public static string MaskVin(string vin) => VinFormat.Mask(vin);
}
