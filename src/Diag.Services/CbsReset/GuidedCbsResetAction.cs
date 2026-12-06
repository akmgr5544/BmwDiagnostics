using Diag.Services.Actions;
using Diag.Services.Safety;
using Diag.Services.SessionLog;

namespace Diag.Services.CbsReset;

/// <summary>
/// Guides the owner through the car's own service-reminder reset on the instrument cluster, reading the reminder
/// values before and after to confirm it worked. The app doesn't change anything in the car itself.
/// </summary>
public sealed class GuidedCbsResetAction(ICbsSource source, IReadOnlyList<string>? steps = null) : GuardedAction<CbsResetReport>
{
    /// <summary>Generic steps. Nothing here is specific to a model; model-specific steps come from observation of the owner's cars.</summary>
    public static IReadOnlyList<string> DefaultSteps { get; } =
    [
        "Switch the ignition on with the engine off.",
        "On the instrument cluster, open the service menu. The exact menu differs by model; see your owner's manual.",
        "Choose the service item you want to reset and confirm the reset on the cluster.",
        "Come back here and say you're done.",
    ];

    private IReadOnlyList<CbsItem>? _before;

    public override string Id => "cbs-reset";

    public override double MinimumVolts(SafetyLimits limits) => limits.CbsResetMinVolts;

    public override async Task<ActionSummary> PrepareAsync(ActionContext context, CancellationToken ct)
    {
        _before = await source.ReadAsync(ct);
        var lines = new List<string> { "You do the reset on the car's own instrument cluster; this app guides you through it." };
        if (_before is null)
        {
            lines.Add("The service values can't be read for this car yet, so the app can't confirm the reset afterwards.");
        }
        else
        {
            lines.Add("Current service values:");
            lines.AddRange(_before.Select(i => $"  {i.Name}: {i.RemainingKm} km, {i.RemainingDays} days left"));
            lines.Add("They are read again afterwards to confirm the reset.");
        }

        return new ActionSummary("Reset the service reminder", lines);
    }

    public override async Task<CbsResetReport> ExecuteAsync(ActionContext context, WriteContext write, CancellationToken ct)
    {
        var all = steps ?? DefaultSteps;
        for (var i = 0; i < all.Count; i++)
        {
            if (!await context.Prompt.WaitForStepAsync(all[i], ct))
            {
                await context.LogAsync(LogStep.Action, $"Owner stopped at step {i + 1} of {all.Count}.", ct: ct);
                return new CbsResetReport(CbsOutcome.Cancelled, _before, After: null);
            }
        }

        var after = await source.ReadAsync(ct);
        var outcome = Classify(_before, after);
        await context.LogAsync(LogStep.Verification, $"Result: {outcome}.", ct: ct);
        return new CbsResetReport(outcome, _before, after);
    }

    private static CbsOutcome Classify(IReadOnlyList<CbsItem>? before, IReadOnlyList<CbsItem>? after)
    {
        if (before is null || after is null)
        {
            return CbsOutcome.CouldNotConfirm;
        }

        var earlier = before.ToDictionary(i => i.Name);
        var increased = after.Any(now =>
            earlier.TryGetValue(now.Name, out var was)
            && (now.RemainingKm > was.RemainingKm || now.RemainingDays > was.RemainingDays));
        return increased ? CbsOutcome.ResetConfirmed : CbsOutcome.NotChanged;
    }
}
