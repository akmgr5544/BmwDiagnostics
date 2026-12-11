using Avalonia.Controls;
using Avalonia.Threading;

namespace Diag.App.Shell;

public partial class MainWindow : Window
{
    private ShellViewModel? _shell;
    private CloseGuard? _closeGuard;
    private bool _closing;

    /// <summary>For the XAML previewer only; the app creates the window with the constructor below.</summary>
    public MainWindow() => InitializeComponent();

    public MainWindow(ShellViewModel shell, IOperationTracker tracker, WindowFileSaver fileSaver, WindowClipboardService clipboard)
        : this()
    {
        fileSaver.Attach(this);
        clipboard.Attach(this);
        Attach(shell, new CloseGuard(tracker, new WindowDialogService(this)));
    }

    /// <summary>For tests: the same window with a close guard whose questions the test answers.</summary>
    internal MainWindow(ShellViewModel shell, CloseGuard closeGuard)
        : this()
    {
        Attach(shell, closeGuard);
    }

    private void Attach(ShellViewModel shell, CloseGuard closeGuard)
    {
        _shell = shell;
        _closeGuard = closeGuard;
        DataContext = shell;
    }

    /// <summary>
    /// Closing is held while the shell decides (<see cref="ShellViewModel.PrepareToCloseAsync"/>): it asks first when something is
    /// running, stops that work, closes the session, and only then is the window closed. A failed clean-up must not trap the
    /// window open, so the window closes anyway.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_closing || _shell is null || _closeGuard is null)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        _ = CloseAfterCheckAsync();
    }

    private async Task CloseAfterCheckAsync()
    {
        var mayClose = true;
        try
        {
            mayClose = await _shell!.PrepareToCloseAsync(_closeGuard!);
        }
        catch (Exception)
        {
            // The clean-up itself failed (for example a connection that would not close): still let the window close.
        }

        if (!mayClose)
        {
            return;
        }

        _closing = true;
        Dispatcher.UIThread.Post(Close); // after the current close request has finished, not from inside it
    }
}
