using Avalonia;
using Avalonia.Styling;

namespace Diag.App.Theme;

/// <summary>Applies the owner's appearance choice to the running app.</summary>
public sealed class ThemeService(Application application)
{
    public void Apply(ThemeChoice choice) =>
        application.RequestedThemeVariant = choice switch
        {
            ThemeChoice.Light => ThemeVariant.Light,
            ThemeChoice.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
}
