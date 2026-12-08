using System.Globalization;
using Diag.Services.SessionLog;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Storage;

/// <summary>
/// One car's SQLite file: the append-only audit log, and (see <c>CarStore.Snapshots.cs</c>) the saved fault lists.
/// The database itself rejects updates and deletes on the audit log.
/// </summary>
public sealed partial class CarStore : ISessionLog, IAsyncDisposable
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS audit_log (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            at_utc TEXT NOT NULL,
            action_id TEXT NOT NULL,
            step TEXT NOT NULL,
            unit INTEGER NULL,
            detail TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS last_check (
            id INTEGER PRIMARY KEY CHECK (id = 1),
            at_utc TEXT NOT NULL,
            units INTEGER NOT NULL,
            faults INTEGER NOT NULL,
            verdict TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS fault_snapshot (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            saved_at_utc TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS fault_snapshot_item (
            snapshot_id INTEGER NOT NULL REFERENCES fault_snapshot(id) ON DELETE CASCADE,
            unit INTEGER NOT NULL,
            code INTEGER NOT NULL,
            status INTEGER NOT NULL);
        CREATE TRIGGER IF NOT EXISTS audit_log_no_update BEFORE UPDATE ON audit_log
            BEGIN SELECT RAISE(ABORT, 'The audit log is append-only.'); END;
        CREATE TRIGGER IF NOT EXISTS audit_log_no_delete BEFORE DELETE ON audit_log
            BEGIN SELECT RAISE(ABORT, 'The audit log is append-only.'); END;
        """;

    private readonly SqliteConnection _connection;
    private readonly TimeProvider _time;

    private CarStore(SqliteConnection connection, string vin, string path, TimeProvider time)
    {
        _connection = connection;
        _time = time;
        Vin = vin;
        FileKey = Path.GetFileNameWithoutExtension(path)[..Math.Min(8, Path.GetFileNameWithoutExtension(path).Length)];
    }

    /// <summary>The car's VIN, stored inside the file.</summary>
    public string Vin { get; }

    /// <summary>The first 8 characters of the file name; identifies the car's file without revealing the VIN.</summary>
    public string FileKey { get; }

    /// <summary>
    /// Opens (or creates) the file for this car. Throws <see cref="InvalidOperationException"/> when the file already
    /// belongs to a different VIN.
    /// </summary>
    public static async Task<CarStore> OpenAsync(string path, string vin, TimeProvider time, CancellationToken ct)
    {
        var normalized = vin.Trim().ToUpperInvariant();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var connection = await ConnectAsync(path, mustExist: false, ct);
        try
        {
            await ExecuteAsync(connection, Schema, ct);
            await ExecuteAsync(
                connection,
                "INSERT OR IGNORE INTO meta (key, value) VALUES ('vin', $vin), ('created_utc', $now)",
                ct,
                ("$vin", normalized),
                ("$now", time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)));
            var stored = await ReadVinAsync(connection, ct);
            if (stored != normalized)
            {
                throw new InvalidOperationException("This data file belongs to a different car.");
            }

            return new CarStore(connection, normalized, path, time);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Opens a car's existing file and reads its VIN from inside it.</summary>
    public static async Task<CarStore> OpenExistingAsync(string path, TimeProvider time, CancellationToken ct)
    {
        var connection = await ConnectAsync(path, mustExist: true, ct);
        try
        {
            await ExecuteAsync(connection, Schema, ct);
            return new CarStore(connection, await ReadVinAsync(connection, ct), path, time);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async Task AppendAsync(LogEntry entry, CancellationToken ct) =>
        await ExecuteAsync(
            _connection,
            "INSERT INTO audit_log (at_utc, action_id, step, unit, detail) VALUES ($at, $action, $step, $unit, $detail)",
            ct,
            ("$at", entry.At.ToString("O", CultureInfo.InvariantCulture)),
            ("$action", entry.ActionId),
            ("$step", entry.Step.ToString()),
            ("$unit", entry.Unit is { } unit ? (int)unit : DBNull.Value),
            ("$detail", entry.Detail));

    public async Task<IReadOnlyList<LogEntry>> ReadAllAsync(CancellationToken ct)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT at_utc, action_id, step, unit, detail FROM audit_log ORDER BY id";
        await using var reader = await command.ExecuteReaderAsync(ct);
        var entries = new List<LogEntry>();
        while (await reader.ReadAsync(ct))
        {
            entries.Add(new LogEntry(
                DateTimeOffset.Parse(reader.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(1),
                Enum.Parse<LogStep>(reader.GetString(2)),
                reader.IsDBNull(3) ? null : (byte)reader.GetInt32(3),
                reader.GetString(4)));
        }

        return entries;
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private static async Task<SqliteConnection> ConnectAsync(string path, bool mustExist, CancellationToken ct)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mustExist ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());
        try
        {
            await connection.OpenAsync(ct);
            // secure_delete overwrites deleted rows, so a deleted fault list doesn't linger in the file.
            await ExecuteAsync(connection, "PRAGMA foreign_keys = ON; PRAGMA secure_delete = ON;", ct);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<string> ReadVinAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = 'vin'";
        return (string?)await command.ExecuteScalarAsync(ct)
            ?? throw new InvalidOperationException("This data file has no VIN recorded, so it isn't a car file.");
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(ct);
    }
}
