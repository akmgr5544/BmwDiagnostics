using Diag.Services.Safety;

namespace Diag.Services.Actions;

/// <summary>How the app asks the owner things. The CLI implements it with text; the app will use screens.</summary>
public interface IActionPrompt
{
    /// <summary>
    /// Shows the safety check results (what was measured, what couldn't be read, what failed). The gate calls this once per
    /// run, right after the checks and before it returns a refusal or asks any question, so a screen can show every check
    /// at once. A prompt that has nothing to show can do nothing.
    /// </summary>
    Task ShowChecksAsync(GuardResult check, CancellationToken ct);

    /// <summary>Shows what is about to happen and asks to continue. False means "no".</summary>
    Task<bool> ConfirmAsync(ActionSummary summary, CancellationToken ct);

    /// <summary>Asks the owner to confirm something the app couldn't measure. False means "no".</summary>
    Task<bool> ConfirmFactAsync(OwnerFact fact, CancellationToken ct);

    /// <summary>Shows one step the owner must do on the car and waits for "done". False means the owner stopped.</summary>
    Task<bool> WaitForStepAsync(string instruction, CancellationToken ct);
}
