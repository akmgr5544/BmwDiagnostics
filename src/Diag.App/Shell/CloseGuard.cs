using Diag.App.Resources;

namespace Diag.App.Shell;

/// <summary>
/// Decides whether the window may close. With nothing running it says yes at once; while an operation runs it asks first,
/// and only the owner's "yes" lets the window close. Cancelling the operation is the caller's next step
/// (<see cref="ShellViewModel.PrepareToCloseAsync"/>).
/// </summary>
public sealed class CloseGuard(IOperationTracker tracker, IDialogService dialogs)
{
    /// <summary>The description the health check gives its operation; it selects the scan wording.</summary>
    public const string HealthCheckOperation = "health check";

    public Task<bool> CanCloseAsync()
    {
        if (!tracker.IsBusy)
        {
            return Task.FromResult(true);
        }

        var key = tracker.CurrentDescription == HealthCheckOperation ? "Close.BusyCheck" : "Close.Busy";
        return dialogs.ConfirmAsync(Text.Get(key));
    }
}
