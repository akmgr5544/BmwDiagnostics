using Diag.Services.Storage;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Snapshots;

/// <summary>Applies the owner's retention setting to every car's saved fault lists.</summary>
public static class SnapshotRetention
{
    /// <summary>Deletes saved lists older than the retention period; does nothing when retention is off. Returns how many were deleted.</summary>
    public static async Task<int> ApplyAsync(string dataDir, TimeProvider time, CancellationToken ct)
    {
        if (StoreSettings.Load(dataDir).SnapshotRetentionDays is not { } days)
        {
            return 0;
        }

        var folder = Path.Combine(dataDir, "cars");
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.sqlite"))
        {
            try
            {
                await using var store = await CarStore.OpenExistingAsync(file, time, ct);
                deleted += await store.DeleteOlderThanAsync(TimeSpan.FromDays(days), ct);
            }
            catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
            {
                // A file that isn't a readable car file is left alone; retention never fails a command.
            }
        }

        return deleted;
    }
}
