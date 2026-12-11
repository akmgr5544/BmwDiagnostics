using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Diag.App.Resources;

namespace Diag.App.Shell;

/// <summary>
/// Saves through the system "Save as" picker of the main window. The window does not exist when the container is built, so the
/// window attaches itself afterwards; until then (or if the platform has no picker) saving fails instead of silently doing nothing.
/// </summary>
public sealed class WindowFileSaver : IFileSaver
{
    private Window? _owner;

    internal void Attach(Window owner) => _owner = owner;

    public async Task<bool> SaveTextAsync(string suggestedName, string text, CancellationToken ct = default)
    {
        var provider = (_owner is null ? null : TopLevel.GetTopLevel(_owner)?.StorageProvider)
            ?? throw new InvalidOperationException("No window to show the save dialog over.");

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = "txt",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(Text.Get("Health.Save.FileType")) { Patterns = ["*.txt"] }],
        });
        if (file is null)
        {
            return false; // the owner cancelled
        }

        await using var stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
        {
            stream.SetLength(0); // overwriting a longer file must not leave its tail behind
        }

        await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
        await writer.WriteAsync(text.AsMemory(), ct);
        return true;
    }
}
