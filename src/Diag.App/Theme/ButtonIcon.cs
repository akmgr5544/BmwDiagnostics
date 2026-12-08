using Avalonia;
using Avalonia.Controls;

namespace Diag.App.Theme;

/// <summary>
/// Attached property for the button styles: set <c>ButtonIcon.Key</c> on a <see cref="Button"/> to show the
/// <c>Icon.&lt;Key&gt;</c> icon (18 px, in the button's foreground) left of its content with an 8 px gap.
/// The template in Styles.axaml reads it; nothing else is needed.
/// </summary>
public static class ButtonIcon
{
    public static readonly AttachedProperty<string?> KeyProperty =
        AvaloniaProperty.RegisterAttached<Button, Button, string?>("Key");

    public static string? GetKey(Button button) => button.GetValue(KeyProperty);

    public static void SetKey(Button button, string? value) => button.SetValue(KeyProperty, value);
}
