using Diag.Services.Safety;

namespace Diag.Services.Actions;

/// <summary>An action that changes the car (or guides the owner through changing it). It runs only through <see cref="GuardedActionRunner"/>.</summary>
public abstract class GuardedAction<TResult>
{
    /// <summary>A short id for the audit log, e.g. <c>clear-faults</c>.</summary>
    public abstract string Id { get; }

    /// <summary>The lowest battery voltage this action may run at.</summary>
    public abstract double MinimumVolts(SafetyLimits limits);

    /// <summary>Read-only: looks at the car and says what would change.</summary>
    public abstract Task<ActionSummary> PrepareAsync(ActionContext context, CancellationToken ct);

    /// <summary>Does the work and verifies it. Runs only after the checks passed and the owner confirmed.</summary>
    public abstract Task<TResult> ExecuteAsync(ActionContext context, WriteContext write, CancellationToken ct);
}
