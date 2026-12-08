using Diag.App.Resources;

namespace Diag.App.Shell;

/// <summary>One sidebar entry (<paramref name="IconKey"/> is the Lucide icon shown before its title). A disabled entry says why in its <see cref="Note"/> (shown as a tooltip).</summary>
public sealed record NavigationItem(string Key, string TitleKey, string IconKey, bool IsEnabled, string? NoteKey = null)
{
    public string Title => Text.Get(TitleKey);

    public string? Note => NoteKey is null ? null : Text.Get(NoteKey);
}
