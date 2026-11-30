using Diag.Knowledge.Model;
using Diag.Protocols.Uds;

namespace Diag.Services.HealthCheck.Model;

/// <summary>A fault code read from the car, joined with the pack's explanation if there is one.</summary>
public sealed record FoundFault(DtcRecord Dtc, FaultInfo? Info)
{
    /// <summary>The pack's severity; a code the pack doesn't describe is <see cref="Severity.Unknown"/>, never guessed.</summary>
    public Severity Severity => Info?.Severity ?? Severity.Unknown;

    public bool IsDescribed => Info is not null;
}
