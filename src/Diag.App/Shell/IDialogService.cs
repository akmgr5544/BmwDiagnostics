namespace Diag.App.Shell;

/// <summary>Asks the owner a yes/no question in a modal dialog. Closing the dialog counts as "no".</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(string message, CancellationToken ct = default);
}
