using System.Globalization;
using Diag.Protocols.Uds;
using Diag.Services.SessionLog;
using Diag.Services.Snapshots;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Storage;

public sealed partial class CarStore : IFaultSnapshotStore
{
    private const string SnapshotActionId = "snapshots";

    public async Task<long> SaveAsync(IReadOnlyList<SavedFault> faults, CancellationToken ct)
    {
        await using var transaction = (SqliteTransaction)await _connection.BeginTransactionAsync(ct);
        var now = _time.GetUtcNow();

        await using var insert = _connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO fault_snapshot (saved_at_utc) VALUES ($at); SELECT last_insert_rowid();";
        insert.Parameters.AddWithValue("$at", now.ToString("O", CultureInfo.InvariantCulture));
        var id = (long)(await insert.ExecuteScalarAsync(ct))!;

        foreach (var fault in faults)
        {
            await using var item = _connection.CreateCommand();
            item.Transaction = transaction;
            item.CommandText =
                "INSERT INTO fault_snapshot_item (snapshot_id, unit, code, status) VALUES ($id, $unit, $code, $status)";
            item.Parameters.AddWithValue("$id", id);
            item.Parameters.AddWithValue("$unit", (int)fault.Unit);
            item.Parameters.AddWithValue("$code", (long)fault.Code);
            item.Parameters.AddWithValue("$status", (int)fault.Status);
            await item.ExecuteNonQueryAsync(ct);
        }

        await AppendAuditAsync(transaction, now, $"Saved fault list {id}: {Counts(faults)}.", ct);
        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<IReadOnlyList<FaultSnapshot>> ListAsync(CancellationToken ct)
    {
        var snapshots = new List<(long Id, DateTimeOffset SavedAt)>();
        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = "SELECT id, saved_at_utc FROM fault_snapshot ORDER BY id";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                snapshots.Add((
                    reader.GetInt64(0),
                    DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
            }
        }

        var result = new List<FaultSnapshot>(snapshots.Count);
        foreach (var (id, savedAt) in snapshots)
        {
            result.Add(new FaultSnapshot(id, savedAt, await ReadFaultsAsync(id, ct)));
        }

        return result;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct)
    {
        var faults = await ReadFaultsAsync(id, ct);
        await using var transaction = (SqliteTransaction)await _connection.BeginTransactionAsync(ct);

        await using var delete = _connection.CreateCommand();
        delete.Transaction = transaction;
        delete.CommandText = "DELETE FROM fault_snapshot WHERE id = $id";
        delete.Parameters.AddWithValue("$id", id);
        if (await delete.ExecuteNonQueryAsync(ct) == 0)
        {
            return false;
        }

        await AppendAuditAsync(transaction, _time.GetUtcNow(), $"Deleted saved fault list {id} ({Counts(faults)}).", ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<int> DeleteAllAsync(CancellationToken ct)
    {
        var deleted = 0;
        foreach (var snapshot in await ListAsync(ct))
        {
            deleted += await DeleteAsync(snapshot.Id, ct) ? 1 : 0;
        }

        return deleted;
    }

    public async Task<int> DeleteOlderThanAsync(TimeSpan age, CancellationToken ct)
    {
        var cutoff = _time.GetUtcNow() - age;
        var deleted = 0;
        foreach (var snapshot in (await ListAsync(ct)).Where(s => s.SavedAt < cutoff))
        {
            deleted += await DeleteAsync(snapshot.Id, ct) ? 1 : 0;
        }

        return deleted;
    }

    private async Task<IReadOnlyList<SavedFault>> ReadFaultsAsync(long snapshotId, CancellationToken ct)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT unit, code, status FROM fault_snapshot_item WHERE snapshot_id = $id ORDER BY rowid";
        command.Parameters.AddWithValue("$id", snapshotId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var faults = new List<SavedFault>();
        while (await reader.ReadAsync(ct))
        {
            faults.Add(new SavedFault((byte)reader.GetInt32(0), (uint)reader.GetInt64(1), (DtcStatus)reader.GetInt32(2)));
        }

        return faults;
    }

    private async Task AppendAuditAsync(SqliteTransaction transaction, DateTimeOffset at, string detail, CancellationToken ct)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO audit_log (at_utc, action_id, step, unit, detail) VALUES ($at, $action, $step, NULL, $detail)";
        command.Parameters.AddWithValue("$at", at.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$action", SnapshotActionId);
        command.Parameters.AddWithValue("$step", nameof(LogStep.Snapshot));
        command.Parameters.AddWithValue("$detail", detail);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>"2 units, 3 codes": counts only, never the codes themselves.</summary>
    private static string Counts(IReadOnlyList<SavedFault> faults) =>
        $"{faults.Select(f => f.Unit).Distinct().Count()} units, {faults.Count} codes";
}
