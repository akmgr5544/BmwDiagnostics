using Diag.App.Resources;

namespace Diag.App.Shell;

/// <summary>
/// Decides whether the window may close. With nothing running it says yes at once; while an operation runs it asks first,
/// and only the owner's "yes" lets the window close. Cancelling the operation is the caller's next step
/// (<see cref="ShellViewModel.PrepareToCloseAsync"/>).
/// </summary>
public sealed class CloseGuard(IOperationTracker tracker, IDialogService dialogs)
{
    public Task<bool> CanCloseAsync() =>
        tracker.IsBusy ? dialogs.ConfirmAsync(Text.Get("Close.Busy")) : Task.FromResult(true);
}
