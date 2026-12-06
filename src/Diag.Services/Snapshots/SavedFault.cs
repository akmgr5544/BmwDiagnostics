using Diag.Protocols.Uds;

namespace Diag.Services.Snapshots;

/// <summary>One fault code saved from a control unit before a clear.</summary>
public sealed record SavedFault(byte Unit, uint Code, DtcStatus Status);
