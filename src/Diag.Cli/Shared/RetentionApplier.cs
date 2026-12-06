
using Diag.Services.Snapshots;

namespace Diag.Cli.Shared;

/// <summary>Applies the owner's automatic-deletion setting (off by default) and says so when it deleted something.</summary>
internal sealed class RetentionApplier(CliConsole console, TimeProvider time)
{
    public async Task ApplyAsync(string dataDir, CancellationToken ct)
    {
        var deleted = await SnapshotRetention.ApplyAsync(dataDir, time, ct);
        if (deleted > 0)
        {
            await console.Out.WriteLineAsync($"Deleted {SavedListText.Count(deleted)} older than the retention period.");
        }
    }
}
