namespace Diag.Services.SessionLog;

/// <summary>The audit log of everything done to a car. Append-only: entries are never changed or removed.</summary>
public interface ISessionLog
{
    Task AppendAsync(LogEntry entry, CancellationToken ct);

    Task<IReadOnlyList<LogEntry>> ReadAllAsync(CancellationToken ct);
}
