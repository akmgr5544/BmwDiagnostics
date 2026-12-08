using System.Globalization;
using System.Resources;

namespace Diag.App.Resources;

/// <summary>
/// The app's user-facing text, looked up by key from <c>Strings.resx</c> (English now; more languages are added as resource
/// files, with no change to the views). An unknown key shows as <c>[the.key]</c>: visible, never a crash.
/// </summary>
public static class Text
{
    private static readonly ResourceManager Manager = new("Diag.App.Resources.Strings", typeof(Text).Assembly);

    public static string Get(string key) => Manager.GetString(key, CultureInfo.CurrentUICulture) ?? $"[{key}]";

    /// <summary>The text for <paramref name="key"/> with its <c>{0}</c> placeholders filled in. An unknown key shows as <c>[the.key]</c>.</summary>
    public static string Format(string key, params object[] args)
    {
        var text = Manager.GetString(key, CultureInfo.CurrentUICulture);
        return text is null ? $"[{key}]" : string.Format(CultureInfo.CurrentCulture, text, args);
    }
}
