using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace Diag.App.Shell;

/// <summary>The main window's system clipboard. Attached by the window after the container is built (see <see cref="WindowFileSaver"/>).</summary>
public sealed class WindowClipboardService : IClipboardService
{
    private Window? _owner;

    internal void Attach(Window owner) => _owner = owner;

    public async Task SetTextAsync(string text, CancellationToken ct = default)
    {
        var clipboard = (_owner is null ? null : TopLevel.GetTopLevel(_owner)?.Clipboard)
            ?? throw new InvalidOperationException("No clipboard is available.");
        await clipboard.SetTextAsync(text);
    }
}
