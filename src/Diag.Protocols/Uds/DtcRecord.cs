namespace Diag.Protocols.Uds;

/// <summary>One stored fault code (3-byte DTC) and its status byte.</summary>
public readonly record struct DtcRecord(uint Code, DtcStatus Status)
{
    /// <summary>The fault is failing right now (status bit testFailed).</summary>
    public bool IsActive => Status.HasFlag(DtcStatus.TestFailed);

    /// <summary>The code as six hex digits, e.g. <c>12A4B1</c>.</summary>
    public string CodeText => Code.ToString("X6");
}
