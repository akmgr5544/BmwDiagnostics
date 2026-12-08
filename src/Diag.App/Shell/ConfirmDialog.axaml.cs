using Avalonia.Controls;

namespace Diag.App.Shell;

/// <summary>A small yes/no window. The answer is the dialog's result; closing the window counts as "no".</summary>
public partial class ConfirmDialog : Window
{
    // The controls are looked up by name instead of using the fields Avalonia generates at build time: the build works either
    // way, but IDEs often can't see generated fields and show false errors.
    private readonly TextBlock _messageText;

    public ConfirmDialog()
    {
        InitializeComponent();
        _messageText = this.GetControl<TextBlock>("MessageText");
        this.GetControl<Button>("YesButton").Click += (_, _) => Close(true);
        this.GetControl<Button>("NoButton").Click += (_, _) => Close(false);
    }

    public string Message
    {
        set => _messageText.Text = value;
    }
}

/// <summary>Shows <see cref="ConfirmDialog"/> over the given window.</summary>
public sealed class WindowDialogService(Window owner) : IDialogService
{
    public async Task<bool> ConfirmAsync(string message, CancellationToken ct = default) =>
        await new ConfirmDialog { Message = message }.ShowDialog<bool?>(owner) == true;
}
