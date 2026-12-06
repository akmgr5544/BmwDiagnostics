namespace Diag.Services.Snapshots;

/// <summary>A fault list saved before a clear. The owner can delete it later.</summary>
public sealed record FaultSnapshot(long Id, DateTimeOffset SavedAt, IReadOnlyList<SavedFault> Faults);
