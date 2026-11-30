namespace Diag.Protocols.Uds;

/// <summary>DTC status byte (ISO 14229-1, DTCStatusMask bits).</summary>
[Flags]
public enum DtcStatus : byte
{
    None = 0x00,
    TestFailed = 0x01,
    TestFailedThisOperationCycle = 0x02,
    Pending = 0x04,
    Confirmed = 0x08,
    TestNotCompletedSinceLastClear = 0x10,
    TestFailedSinceLastClear = 0x20,
    TestNotCompletedThisOperationCycle = 0x40,
    WarningIndicatorRequested = 0x80,
}
