using Diag.Services.HealthCheck.Model;

namespace Diag.Services.ClearFaults;

/// <summary>Why a fault is listed as "came back".</summary>
public enum ComebackKind
{
    /// <summary>It was there before the clear and is still there: a real, persistent fault.</summary>
    Persisted,

    /// <summary>It was not there before the clear and appeared afterwards.</summary>
    New,

    /// <summary>The unit couldn't be read before the clear, so we can't say whether it was already there.</summary>
    BeforeUnknown,
}

public sealed record ClearedFault(byte Unit, FoundFault Fault);

/// <summary>A fault found after the clear. <see cref="Fault"/> carries the status as read after the clear.</summary>
public sealed record ReturnedFault(byte Unit, FoundFault Fault, ComebackKind Kind);

/// <summary>A unit whose faults we can't call cleared (or couldn't read at all), with a plain-language reason.</summary>
public sealed record UnitProblem(byte Unit, string Reason, IReadOnlyList<FoundFault> FaultsBefore);

/// <summary>
/// What a clear did, in three honest groups. A fault is only in <see cref="Cleared"/> when it was read before and
/// the unit answered the re-read without it.
/// </summary>
public sealed record ClearReport(
    IReadOnlyList<ClearedFault> Cleared,
    IReadOnlyList<ReturnedFault> CameBack,
    IReadOnlyList<UnitProblem> DidNotRespond,
    bool NothingToClear);
