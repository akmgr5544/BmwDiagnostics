using System.Globalization;
using Diag.Services.HealthCheck.Model;

namespace Diag.Services.Storage;

public sealed partial class CarStore
{
    /// <summary>Saves the summary of the latest health check. Only the newest one is kept. This is not an audit entry: nothing was written to the car.</summary>
    public async Task SaveLastCheckAsync(LastCheck check, CancellationToken ct) =>
        await ExecuteAsync(
            _connection,
            "INSERT OR REPLACE INTO last_check (id, at_utc, units, faults, verdict) VALUES (1, $at, $units, $faults, $verdict)",
            ct,
            ("$at", check.At.ToString("O", CultureInfo.InvariantCulture)),
            ("$units", check.Units),
            ("$faults", check.Faults),
            ("$verdict", check.Verdict.ToString()));

    /// <summary>The latest saved health check summary, or null when none was saved (or its verdict is not one this version knows).</summary>
    public async Task<LastCheck?> ReadLastCheckAsync(CancellationToken ct)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT at_utc, units, faults, verdict FROM last_check WHERE id = 1";
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || !Enum.TryParse<Verdict>(reader.GetString(3), out var verdict))
        {
            return null;
        }

        return new LastCheck(
            DateTimeOffset.Parse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.GetInt32(1),
            reader.GetInt32(2),
            verdict);
    }
}
