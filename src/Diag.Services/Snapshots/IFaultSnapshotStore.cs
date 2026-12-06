namespace Diag.Services.Snapshots;

/// <summary>
/// Fault lists saved before a clear. Kept apart from the append-only audit log so the owner can delete them; the audit
/// log only records that a list was saved or deleted (counts, never codes).
/// </summary>
public interface IFaultSnapshotStore
{
    Task<long> SaveAsync(IReadOnlyList<SavedFault> faults, CancellationToken ct);

    Task<IReadOnlyList<FaultSnapshot>> ListAsync(CancellationToken ct);

    /// <summary>Returns false when there is no list with this id.</summary>
    Task<bool> DeleteAsync(long id, CancellationToken ct);

    Task<int> DeleteAllAsync(CancellationToken ct);

    /// <summary>Deletes lists saved longer ago than <paramref name="age"/>; returns how many.</summary>
    Task<int> DeleteOlderThanAsync(TimeSpan age, CancellationToken ct);
}
