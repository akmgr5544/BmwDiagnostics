using Diag.Services.Safety;

namespace Diag.Services.Actions;

/// <summary>How the app asks the owner things. The CLI implements it with text; the app will use screens.</summary>
public interface IActionPrompt
{
    /// <summary>Shows what is about to happen and asks to continue. False means "no".</summary>
    Task<bool> ConfirmAsync(ActionSummary summary, CancellationToken ct);

    /// <summary>Asks the owner to confirm something the app couldn't measure. False means "no".</summary>
    Task<bool> ConfirmFactAsync(OwnerFact fact, CancellationToken ct);

    /// <summary>Shows one step the owner must do on the car and waits for "done". False means the owner stopped.</summary>
    Task<bool> WaitForStepAsync(string instruction, CancellationToken ct);
}
