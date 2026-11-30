using Diag.Knowledge.Model;

namespace Diag.Services.HealthCheck.Model;

/// <summary>The result for one address. <paramref name="Module"/> is null for a unit the pack doesn't name.</summary>
public sealed record ModuleResult(
    byte Address,
    KnownModule? Module,
    ModuleStatus Status,
    IReadOnlyList<FoundFault> Faults,
    string? Detail)
{
    /// <summary>Optional units (may not be fitted) don't count against completeness when they don't answer.</summary>
    public bool Optional => Module?.Optional ?? false;
}
