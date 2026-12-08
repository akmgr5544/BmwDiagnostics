using Avalonia;
using Diag.App.Features.Settings;
using Diag.App.Theme;
using Diag.Services.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App;

/// <summary>What happens when the app starts: read the saved settings, apply the theme, build the container.</summary>
public static class AppStartup
{
    /// <summary>
    /// The saved theme is applied and the container is built. A missing or broken settings file never stops the app: the
    /// affected settings fall back to their defaults.
    /// </summary>
    public static ServiceProvider Run(Application application, string dataDir)
    {
        var settings = AppSettingsStore.Load(dataDir);
        new ThemeService(application).Apply(settings.Theme);
        return new ServiceCollection().AddDiagApp(dataDir).BuildServiceProvider();
    }

    /// <summary>The folder for the saved data: <c>DIAG_DATA_DIR</c> if set (tests and demos), otherwise the user data folder shared with the CLI.</summary>
    public static string ResolveDataDir() => ResolveDataDir(Environment.GetEnvironmentVariable(App.DataDirVariable));

    /// <summary>The same rule with the variable's value passed in: an empty or missing value means the shared default folder.</summary>
    public static string ResolveDataDir(string? variableValue) =>
        variableValue is { Length: > 0 } ? variableValue : DataFolders.Default();
}
