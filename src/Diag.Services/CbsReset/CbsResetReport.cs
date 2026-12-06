namespace Diag.Services.CbsReset;

public enum CbsOutcome
{
    /// <summary>At least one item has more time or distance left than before.</summary>
    ResetConfirmed,

    /// <summary>Both readings worked and nothing went up, so the reset isn't confirmed.</summary>
    NotChanged,

    /// <summary>A reading wasn't available, so we can't say whether it worked.</summary>
    CouldNotConfirm,

    /// <summary>The owner stopped before the last step.</summary>
    Cancelled,
}

public sealed record CbsResetReport(CbsOutcome Outcome, IReadOnlyList<CbsItem>? Before, IReadOnlyList<CbsItem>? After);
