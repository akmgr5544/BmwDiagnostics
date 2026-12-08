using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Resources;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App.Tests;

public sealed class EndToEndTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-e2e-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // Only the UI tests in this class run on the Avalonia UI thread; touching the application from any other thread throws.
        if (Application.Current is { } app && Dispatcher.UIThread.CheckAccess())
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static List<string> Texts(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(20);
        }

        Assert.True(condition(), "the app did not react in time");
    }

    private static (MainWindow Window, ShellViewModel Shell) StartedApp()
    {
        var services = ((App)Application.Current!).Services;
        var window = services.GetRequiredService<MainWindow>();
        window.Show();
        return (window, services.GetRequiredService<ShellViewModel>());
    }

    [AvaloniaFact]
    public async Task UseDemo_ShowsTheOverviewWithTheDemoBanner_AndNeverTheFullVin()
    {
        var (window, shell) = StartedApp();
        await shell.DisconnectAsync();

        await ((ConnectViewModel)shell.Current).UseDemoCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => shell.Current is OverviewViewModel);
        var texts = Texts(window);

        Assert.Contains(Text.Get("Shell.DemoBanner"), texts);
        Assert.Contains(Text.Get("Overview.Hero.Title"), texts);
        Assert.Contains("12.6 V · demo value", texts);
        Assert.DoesNotContain(texts, t => t.Contains(SessionFixture.CarVin));

        await shell.DisconnectAsync();
    }

    [AvaloniaFact]
    public async Task Disconnect_ReturnsToConnect_AndTheCarFileIsReleased()
    {
        var (window, shell) = StartedApp();
        await shell.DisconnectAsync();
        await ((ConnectViewModel)shell.Current).UseDemoCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => shell.Current is OverviewViewModel);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(TestAppBuilder.DataFolder, "demo", "cars"), "*.sqlite"));

        await shell.DisconnectAsync();

        Assert.IsType<ConnectViewModel>(shell.Current);
        Assert.Contains(Text.Get("Connect.Title"), Texts(window));
        File.Delete(file); // would throw if the file were still held open
        Assert.False(File.Exists(file));
    }

    [AvaloniaFact]
    public void Startup_AppliesTheSavedTheme()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "app-settings.json"), "{ \"theme\": \"Dark\" }");

        using var services = AppStartup.Run(Application.Current!, _dir);

        Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
        Assert.NotNull(services.GetRequiredService<MainWindow>());
    }

    [AvaloniaFact]
    public void Startup_CorruptSettingsFile_StartsWithDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "app-settings.json"), "{ this is not json");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark; // so a "default" start is visible

        using var services = AppStartup.Run(Application.Current!, _dir);

        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
        Assert.NotNull(services.GetRequiredService<MainWindow>());
    }
}
