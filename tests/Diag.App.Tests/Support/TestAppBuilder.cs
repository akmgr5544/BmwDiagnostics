using Avalonia;
using Avalonia.Headless;
using Diag.App.Tests.Support;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Diag.App.Tests.Support;

/// <summary>Starts the real <see cref="App"/> without a screen. The data folder is a throwaway one, never the owner's real one.</summary>
public static class TestAppBuilder
{
    public static string DataFolder { get; } = Path.Combine(Path.GetTempPath(), "diag-app-tests", Guid.NewGuid().ToString("N"));

    public static AppBuilder BuildAvaloniaApp()
    {
        Environment.SetEnvironmentVariable("DIAG_DATA_DIR", DataFolder);
        return AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}
