namespace Diag.Services.Safety;

/// <summary>What the safety guard found. Any refusal stops the action; each fact needs the owner's "yes".</summary>
/// <param name="Refusals">Plain-language reasons the action must not run, each saying what to do.</param>
/// <param name="FactsToConfirm">Things that couldn't be read and must be confirmed by the owner.</param>
/// <param name="Measured">What was actually read, for the log (e.g. "Battery 12.6 V").</param>
public sealed record GuardResult(
    IReadOnlyList<string> Refusals,
    IReadOnlyList<OwnerFact> FactsToConfirm,
    IReadOnlyList<string> Measured)
{
    public bool IsRefused => Refusals.Count > 0;
}
