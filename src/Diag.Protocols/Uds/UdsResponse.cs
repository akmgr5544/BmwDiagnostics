namespace Diag.Protocols.Uds;

/// <summary>A positive UDS response. <see cref="Data"/> excludes the response service id.</summary>
public readonly record struct UdsResponse(byte ServiceId, ReadOnlyMemory<byte> Data);
