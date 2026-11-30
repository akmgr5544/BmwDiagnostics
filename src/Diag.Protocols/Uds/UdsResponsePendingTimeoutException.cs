namespace Diag.Protocols.Uds;

/// <summary>
/// The control unit said "response pending" (<c>7F sid 78</c>) and then never answered in time. Unlike a plain
/// <see cref="TimeoutException"/>, this proves a unit exists at the address.
/// </summary>
public sealed class UdsResponsePendingTimeoutException(byte target)
    : TimeoutException($"Control unit 0x{target:X2} started to answer, then went silent.");
