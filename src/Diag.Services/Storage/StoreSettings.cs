using System.Text.Json;

namespace Diag.Services.Storage;

/// <summary>The owner's storage settings, kept in <c>settings.json</c> in the data folder.</summary>
/// <param name="SnapshotRetentionDays">Saved fault lists older than this many days are deleted. Null means never (the default).</param>
public sealed record StoreSettings(int? SnapshotRetentionDays)
{
    private const string FileName = "settings.json";

    /// <summary>The longest retention period allowed (10 years). Larger values would overflow date arithmetic and mean "never" anyway.</summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>Retention off: saved fault lists are kept until the owner deletes them.</summary>
    public static StoreSettings Off { get; } = new((int?)null);

    /// <summary>A missing, unreadable or nonsensical file (including a value outside 1 to <see cref="MaxRetentionDays"/>) means retention is off: nothing is ever deleted silently.</summary>
    public static StoreSettings Load(string dataDir)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(dataDir, FileName));
            var days = JsonSerializer.Deserialize<Stored>(text)?.SnapshotRetentionDays;
            return new StoreSettings(days is > 0 and <= MaxRetentionDays ? days : null);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return Off;
        }
    }

    public void Save(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(
            Path.Combine(dataDir, FileName),
            JsonSerializer.Serialize(new Stored { SnapshotRetentionDays = SnapshotRetentionDays }));
    }

    private sealed class Stored
    {
        public int? SnapshotRetentionDays { get; set; }
    }
}
