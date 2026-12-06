
using Diag.Services.Snapshots;

namespace Diag.Services.Tests.Support;

/// <summary>An in-memory store of saved fault lists. <see cref="OnSave"/> runs at the moment of saving; <see cref="ThrowOnSave"/> simulates a full disk.</summary>
internal sealed class FakeSnapshotStore : IFaultSnapshotStore
{
    public List<IReadOnlyList<SavedFault>> Saved { get; } = [];

    public Action? OnSave { get; set; }

    public bool ThrowOnSave { get; set; }

    public Task<long> SaveAsync(IReadOnlyList<SavedFault> faults, CancellationToken ct)
    {
        if (ThrowOnSave)
        {
            throw new IOException("The disk is full.");
        }

        OnSave?.Invoke();
        Saved.Add(faults);
        return Task.FromResult((long)Saved.Count);
    }

    public Task<IReadOnlyList<FaultSnapshot>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FaultSnapshot>>(
            [.. Saved.Select((faults, i) => new FaultSnapshot(i + 1, DateTimeOffset.UnixEpoch, faults))]);

    public Task<bool> DeleteAsync(long id, CancellationToken ct) => throw new NotSupportedException();

    public Task<int> DeleteAllAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<int> DeleteOlderThanAsync(TimeSpan age, CancellationToken ct) => throw new NotSupportedException();
}
