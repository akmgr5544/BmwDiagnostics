using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Diag.App.Features.Connect;
using Diag.App.Features.HealthCheck;
using Diag.App.Features.Overview;
using Diag.App.Features.Problems;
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

    [Fact]
    public async Task EndToEnd_Demo_RunCheck_OpenProblem_Back_Export()
    {
        await using var fixture = new SessionFixture();
        var saver = new FakeFileSaver();
        var clipboard = new FakeClipboard();
        var shell = fixture.CreateShell(new OperationTracker(), clipboard, saver);
        var session = await fixture.OpenDemoAsync();
        await shell.OnSessionOpenedAsync(session);

        await ((OverviewViewModel)shell.Current).RunHealthCheckCommand.ExecuteAsync(null);

        var report = Assert.IsType<HealthCheckViewModel>(shell.Current);
        Assert.Equal(2, report.Rows.Count(r => r.IsFault));
        var row = report.Rows.Single(r => r.Title.Contains("12A4B1") || r.Subtitle.Contains("12A4B1"));

        report.OpenProblemCommand.Execute(row);

        var detail = Assert.IsType<ProblemDetailViewModel>(shell.Current);
        Assert.Equal(Text.Get("Health.Pill.Soon"), detail.PillText);
        Assert.NotEmpty(detail.Causes);
        detail.BackCommand.Execute(null);
        Assert.Same(report, shell.Current);

        await report.ExportCommand.ExecuteAsync(null);

        Assert.Equal(1, saver.Calls);
        Assert.NotNull(saver.Text);
        Assert.DoesNotContain(SessionFixture.CarVin, saver.Text);
        Assert.Contains(session.MaskedVin, saver.Text);
        await shell.DisconnectAsync();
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
