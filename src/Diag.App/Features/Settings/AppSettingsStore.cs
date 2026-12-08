using System.Text.Json;
using System.Text.Json.Serialization;
using Diag.App.Theme;

namespace Diag.App.Features.Settings;

/// <summary>
/// Keeps <see cref="AppSettings"/> in <c>&lt;data folder&gt;/app-settings.json</c> (separate from the CLI's own
/// <c>settings.json</c>). A missing, broken or hand-edited file never stops the app: each field that is wrong falls back to
/// its default and the rest of the file is kept.
/// </summary>
public static class AppSettingsStore
{
    private const string FileName = "app-settings.json";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load(string dataDir)
    {
        var defaults = AppSettings.Defaults;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir, FileName)));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return defaults;
            }

            var root = document.RootElement;
            return new AppSettings(
                ReadEnum(root, "theme", defaults.Theme),
                ReadEnum(root, "units", defaults.Units),
                ReadBool(root, "expertMode", defaults.ExpertMode),
                ReadBool(root, "keepSessionLog", defaults.KeepSessionLog),
                ReadBool(root, "hideVin", defaults.HideVin),
                ReadVolts(root, "minVoltsClearFaults", defaults.MinVoltsClearFaults),
                ReadVolts(root, "minVoltsCbsReset", defaults.MinVoltsCbsReset));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return defaults;
        }
    }

    public static void Save(AppSettings settings, string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(settings, WriteOptions));
    }

    private static T ReadEnum<T>(JsonElement root, string name, T fallback) where T : struct, Enum =>
        root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && Enum.TryParse<T>(value.GetString(), ignoreCase: true, out var parsed)
        && Enum.IsDefined(parsed)
            ? parsed
            : fallback;

    private static bool ReadBool(JsonElement root, string name, bool fallback) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : fallback;

    private static double ReadVolts(JsonElement root, string name, double fallback) =>
        root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var volts)
        && double.IsFinite(volts)
        && volts is >= AppSettings.LowestAllowedVolts and <= AppSettings.HighestAllowedVolts
            ? volts
            : fallback;
}
