
using Diag.Services.SessionLog;

namespace Diag.Services.Tests.Support;

/// <summary>An in-memory audit log. <see cref="FailWhen"/> makes chosen appends throw, like a full disk would. Honours cancellation like the real log.</summary>
internal sealed class FakeSessionLog : ISessionLog
{
    public List<LogEntry> Entries { get; } = [];

    public Func<LogEntry, bool>? FailWhen { get; set; }

    public Task AppendAsync(LogEntry entry, CancellationToken ct)
    {
        // Like the real SQLite log: an already-cancelled token stops the write.
        ct.ThrowIfCancellationRequested();
        if (FailWhen?.Invoke(entry) == true)
        {
            throw new IOException("The disk is full.");
        }

        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LogEntry>> ReadAllAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LogEntry>>([.. Entries]);
}
