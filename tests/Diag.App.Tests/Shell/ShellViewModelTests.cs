using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Diag.Knowledge.Loading;
using Diag.Services.Connection;
using Diag.Services.Storage;

namespace Diag.App.Tests.Shell;

public sealed class ShellViewModelTests : IAsyncDisposable
{
    private readonly SessionFixture _fixture = new();

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    private ISessionOpener RealOpener() => new SessionOpener(
        _fixture.DataDir, new EnetSessionFactory(), new KnowledgePackSource(), new CarStoreOpener(TimeProvider.System), TimeProvider.System);

    private readonly OperationTracker _tracker = new();

    private sealed class Dialogs(bool answer) : IDialogService
    {
        public int Asked { get; private set; }

        public Task<bool> ConfirmAsync(string message, CancellationToken ct = default)
        {
            Asked++;
            return Task.FromResult(answer);
        }
    }

    private ShellViewModel Shell(out ConnectViewModel connect)
    {
        connect = new ConnectViewModel(new FakeCarFinder(), new FakeAdapterDetector("USB 10/100 LAN"), RealOpener());
        return new ShellViewModel(
            connect,
            session => new OverviewViewModel(session, TimeProvider.System, Diag.App.Features.Settings.DistanceUnit.Kilometres),
            _tracker,
            (session, navigator) => new Diag.App.Features.HealthCheck.HealthCheckViewModel(session, TimeProvider.System, _tracker, navigator));
    }

    [Fact]
    public void Shell_StartsOnConnect_WithTheSidebarShownButEverythingDisabled()
    {
        var shell = Shell(out var connect);

        Assert.Same(connect, shell.Current);
        Assert.Null(shell.Session);
        Assert.Equal(["overview", "health-check", "problems", "live-data", "service", "settings"], shell.Items.Select(i => i.Key));
        Assert.All(shell.Items, item => Assert.False(item.IsEnabled));
        Assert.Null(shell.SelectedItem);
        Assert.Equal(Text.Get("Shell.NotConnected"), shell.StatusTitle);
        Assert.Equal(Text.Get("Shell.PressLook"), shell.StatusText);
        Assert.Equal(Text.Get("Shell.NotConnected"), shell.CarName);
        Assert.Equal(["LayoutDashboard", "Activity", "TriangleAlert", "Gauge", "Wrench", "Settings"], shell.Items.Select(i => i.IconKey));
        Assert.False(shell.IsDemo);
    }

    [Fact]
    public async Task Shell_AfterSessionOpened_ShowsOverview_AndEnablesOnlyOverview()
    {
        var shell = Shell(out _);

        await shell.OnSessionOpenedAsync(await _fixture.OpenRealAsync());

        var overview = Assert.IsType<OverviewViewModel>(shell.Current);
        Assert.NotNull(overview);
        Assert.Equal("overview", shell.SelectedItem?.Key);
        Assert.Equal([true, true, false, false, false, false], shell.Items.Select(i => i.IsEnabled)); // Overview and Health check
        Assert.Equal(Text.Get("Shell.Connected"), shell.StatusTitle);
        Assert.Equal(Text.Format("Shell.CableLine", "127.0.0.1"), shell.StatusText);
        Assert.Equal(Text.Get("Overview.YourCar"), shell.CarName);
    }

    [Fact]
    public async Task Shell_HealthCheck_IsEnabledPerSession_AndShowsTheReadyScreen()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());

        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");

        var screen = Assert.IsType<Diag.App.Features.HealthCheck.HealthCheckViewModel>(shell.Current);
        Assert.Equal(Diag.App.Features.HealthCheck.HealthCheckState.Ready, screen.State);
        Assert.Equal("health-check", shell.SelectedItem?.Key);
        Assert.False(shell.Items.Single(i => i.Key == "problems").IsEnabled);
    }

    [Fact]
    public async Task Shell_Disconnect_DuringAScan_StopsItWithoutAReport()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");
        var screen = (Diag.App.Features.HealthCheck.HealthCheckViewModel)shell.Current;
        var disconnect = Task.CompletedTask;
        screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.Done) && screen.Done == 1)
            {
                disconnect = shell.DisconnectAsync();
            }
        };

        await screen.RunAsync();
        await disconnect;

        Assert.NotEqual(Diag.App.Features.HealthCheck.HealthCheckState.Report, screen.State);
        Assert.Null(screen.LastReport);
        Assert.False(_tracker.IsBusy);
        Assert.Null(shell.Session);
    }

    [Fact]
    public async Task Overview_RunHealthCheck_NavigatesToHealthCheckAndStarts()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = (OverviewViewModel)shell.Current;

        await overview.RunHealthCheckCommand.ExecuteAsync(null);

        var screen = Assert.IsType<Diag.App.Features.HealthCheck.HealthCheckViewModel>(shell.Current);
        Assert.Equal("health-check", shell.SelectedItem?.Key);
        Assert.Equal(Diag.App.Features.HealthCheck.HealthCheckState.Report, screen.State);
        Assert.NotNull(screen.LastReport);
    }

    [Fact]
    public async Task Overview_RunHealthCheck_WhileAlreadyRunning_OnlyNavigates()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = (OverviewViewModel)shell.Current;
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");
        var screen = (Diag.App.Features.HealthCheck.HealthCheckViewModel)shell.Current;
        var started = 0;
        screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.State) && screen.State == Diag.App.Features.HealthCheck.HealthCheckState.Running)
            {
                started++;
                if (started == 1)
                {
                    shell.SelectedItem = shell.Items.Single(i => i.Key == "overview"); // user walks away mid-scan
                    _ = overview.RunHealthCheckCommand.ExecuteAsync(null); // and presses Run again
                }
            }
        };

        await screen.RunAsync();

        Assert.Equal(1, started);
        Assert.Same(screen, shell.Current);
    }

    [Fact]
    public async Task AfterAScan_OverviewShowsTheNewLastCheckAndProblemCount()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = (OverviewViewModel)shell.Current;
        Assert.Contains("12 days ago", overview.LastCheckText);

        await overview.RunHealthCheckCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => overview.LastCheckText == "Last check: today · 1 problem found"); // the reload runs after the scan, not inside it

        Assert.Equal("Last check: today · 1 problem found", overview.LastCheckText);
    }

    [Fact]
    public async Task Sidebar_ProblemsIsDisabledUntilAReportExists_ThenOpensTheReport()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var problems = shell.Items.Single(i => i.Key == "problems");
        Assert.False(problems.IsEnabled);
        Assert.Equal("Nav.RunCheckFirst", problems.NoteKey);

        await ((OverviewViewModel)shell.Current).RunHealthCheckCommand.ExecuteAsync(null);
        var report = (Diag.App.Features.HealthCheck.HealthCheckViewModel)shell.Current;
        shell.SelectedItem = shell.Items.Single(i => i.Key == "overview");
        Assert.IsType<OverviewViewModel>(shell.Current);

        Assert.True(shell.Items.Single(i => i.Key == "problems").IsEnabled);
        shell.SelectedItem = shell.Items.Single(i => i.Key == "problems");

        Assert.Same(report, shell.Current);
    }

    [Fact]
    public async Task Disconnect_DuringAScanStartedFromOverview_CancelsItAndReturnsToConnect()
    {
        var shell = Shell(out var connect);
        var demo = await _fixture.OpenDemoAsync();
        var before = await demo.Store.ReadLastCheckAsync(CancellationToken.None);
        await shell.OnSessionOpenedAsync(demo);
        var overview = (OverviewViewModel)shell.Current;
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");
        var screen = (Diag.App.Features.HealthCheck.HealthCheckViewModel)shell.Current;
        shell.SelectedItem = shell.Items.Single(i => i.Key == "overview");
        var disconnect = Task.CompletedTask;
        screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(screen.Done) && screen.Done == 1)
            {
                disconnect = shell.DisconnectAsync();
            }
        };

        await overview.RunHealthCheckCommand.ExecuteAsync(null);
        await disconnect;

        Assert.Same(connect, shell.Current);
        Assert.Null(screen.LastReport);
        Assert.False(_tracker.IsBusy);
        var again = await _fixture.OpenDemoAsync();
        Assert.Equal(before?.At, (await again.Store.ReadLastCheckAsync(CancellationToken.None))?.At);
    }

    [Fact]
    public async Task Back_FromAProblemOpenedViaProblems_ReselectsProblems()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        await ((OverviewViewModel)shell.Current).RunHealthCheckCommand.ExecuteAsync(null);
        shell.SelectedItem = shell.Items.Single(i => i.Key == "overview");
        shell.SelectedItem = shell.Items.Single(i => i.Key == "problems");
        var report = (Diag.App.Features.HealthCheck.HealthCheckViewModel)shell.Current;

        report.OpenProblemCommand.Execute(report.Rows.First(r => r.IsFault));
        Assert.Equal("problems", shell.SelectedItem?.Key);
        shell.Back();

        Assert.Same(report, shell.Current);
        Assert.Equal("problems", shell.SelectedItem?.Key);
    }

    [Fact]
    public async Task Shell_DisabledItemsCannotBeSelected()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenRealAsync());

        shell.SelectedItem = shell.Items.Single(i => i.Key == "service");

        Assert.Equal("overview", shell.SelectedItem?.Key);
        Assert.IsType<OverviewViewModel>(shell.Current);
    }

    [Fact]
    public async Task Shell_DemoSession_ShowsTheDemoBanner_RealSessionDoesNot()
    {
        var shell = Shell(out _);

        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        Assert.True(shell.IsDemo);
        Assert.Equal(Text.Get("Shell.DemoLine"), shell.StatusText);
        Assert.Equal(Text.Get("Overview.DemoCar"), shell.CarName);

        await shell.DisconnectAsync();
        await shell.OnSessionOpenedAsync(await _fixture.OpenRealAsync());
        Assert.False(shell.IsDemo);
    }

    [Fact]
    public async Task Shell_Disconnect_DisposesTheSessionAndReturnsToConnect()
    {
        var shell = Shell(out var connect);
        var session = await _fixture.OpenRealAsync();
        await shell.OnSessionOpenedAsync(session);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(_fixture.DataDir, "cars"), "*.sqlite"));

        await shell.DisconnectAsync();

        Assert.Same(connect, shell.Current);
        Assert.Null(shell.Session);
        Assert.All(shell.Items, item => Assert.False(item.IsEnabled));
        File.Delete(file); // would throw if the car file were still held open
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Shell_Disconnect_TwiceIsHarmless_AndWithoutASessionToo()
    {
        var shell = Shell(out _);

        await shell.DisconnectAsync();
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        await shell.DisconnectAsync();
        await shell.DisconnectAsync();

        Assert.Null(shell.Session);
    }

    [Fact]
    public async Task Shell_WhenTheConnectScreenOpensASession_TheShellShowsTheOverview()
    {
        var shell = Shell(out var connect);

        await connect.UseDemoCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => shell.Current is OverviewViewModel);

        Assert.True(shell.IsDemo);
        await shell.DisconnectAsync();
    }

    [Fact]
    public async Task Shell_OpeningASecondSession_ClosesTheFirstOne()
    {
        var shell = Shell(out _);
        var first = await _fixture.OpenDemoAsync();
        await shell.OnSessionOpenedAsync(first);
        var firstFile = Assert.Single(Directory.GetFiles(Path.Combine(_fixture.DataDir, "demo", "cars"), "*.sqlite"));

        await shell.OnSessionOpenedAsync(await _fixture.OpenRealAsync());

        File.Delete(firstFile); // the first session's file must have been released
        Assert.False(File.Exists(firstFile));
    }

    private sealed partial class StubScreen : CommunityToolkit.Mvvm.ComponentModel.ObservableObject;

    [Fact]
    public async Task Navigate_SetsCurrentAndSelectsTheKeyedItem()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        shell.RegisterScreen("health-check", new StubScreen());
        var screen = new StubScreen();

        shell.Navigate(screen, "health-check");

        Assert.Same(screen, shell.Current);
        Assert.Equal("health-check", shell.SelectedItem?.Key);
    }

    [Fact]
    public async Task Back_ReturnsToThePreviousScreen()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = shell.Current;
        shell.Navigate(new StubScreen());

        shell.Back();

        Assert.Same(overview, shell.Current);
    }

    [Fact]
    public async Task Back_WithNoHistory_DoesNothing()
    {
        var shell = Shell(out var connect);

        shell.Back();
        Assert.Same(connect, shell.Current);

        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = shell.Current;
        shell.Back();
        Assert.Same(overview, shell.Current);
    }

    [Fact]
    public async Task SelectingAnEnabledItem_SwitchesCurrent()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = shell.Current;
        var stub = new StubScreen();
        shell.RegisterScreen("health-check", stub);
        Assert.Same(overview, shell.Current); // registering another key does not switch

        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");

        Assert.Same(stub, shell.Current);
    }

    [Fact]
    public async Task NavigateToDetail_ThenBack_ReturnsAndReselectsTheOwningItem()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var report = new StubScreen();
        var problems = new StubScreen();
        shell.RegisterScreen("health-check", report);
        shell.RegisterScreen("problems", problems);
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");

        shell.Navigate(new StubScreen(), "problems");
        Assert.Equal("problems", shell.SelectedItem?.Key);
        shell.Back();

        Assert.Same(report, shell.Current);
        Assert.Equal("health-check", shell.SelectedItem?.Key);
    }

    [Fact]
    public async Task SidebarSelect_ClearsHistory()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        shell.RegisterScreen("health-check", new StubScreen());
        shell.Navigate(new StubScreen());
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");
        var shown = shell.Current;

        shell.Back();

        Assert.Same(shown, shell.Current);
    }

    [Fact]
    public async Task Navigate_ToTheSameScreen_AddsNoHistory()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = shell.Current;
        var screen = new StubScreen();
        shell.Navigate(screen);
        shell.Navigate(screen);

        shell.Back();
        Assert.Same(overview, shell.Current);
        shell.Back();
        Assert.Same(overview, shell.Current);
    }

    [Fact]
    public async Task Disconnect_ForgetsScreensAndHistory_AfterReconnectNothingCarriesOver()
    {
        var shell = Shell(out var connect);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        shell.RegisterScreen("live-data", new StubScreen());
        shell.Navigate(new StubScreen());

        await shell.DisconnectAsync();
        shell.Back();
        Assert.Same(connect, shell.Current);

        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var overview = shell.Current;
        shell.Back();
        Assert.Same(overview, shell.Current);
        Assert.False(shell.Items.Single(i => i.Key == "live-data").IsEnabled);
    }

    [Fact]
    public void RegisterScreen_WhileDisconnected_IsIgnored()
    {
        var shell = Shell(out var connect);

        shell.RegisterScreen("health-check", new StubScreen());

        Assert.All(shell.Items, item => Assert.False(item.IsEnabled));
        Assert.Same(connect, shell.Current);
    }

    [Fact]
    public async Task RegisteredScreen_EnablesItsSidebarItem_AndSelectingItShowsIt()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var stub = new StubScreen();

        shell.RegisterScreen("health-check", stub);
        shell.SelectedItem = shell.Items.Single(i => i.Key == "health-check");

        Assert.True(shell.Items.Single(i => i.Key == "health-check").IsEnabled);
        Assert.Same(stub, shell.Current);
        Assert.Equal("health-check", shell.SelectedItem?.Key);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < until)
        {
            await Task.Delay(20);
        }

        Assert.True(condition(), "the shell did not react in time");
    }

    [Fact]
    public async Task DisconnectCommand_IsOffUntilConnected_ThenReturnsToConnect()
    {
        var shell = Shell(out var connect);
        Assert.False(shell.DisconnectCommand.CanExecute(null));

        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        Assert.True(shell.DisconnectCommand.CanExecute(null));
        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.Same(connect, shell.Current);
        Assert.False(shell.DisconnectCommand.CanExecute(null));
    }

    [Fact]
    public async Task PrepareToClose_NothingRunning_DisconnectsWithoutAsking()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var dialogs = new Dialogs(answer: false);

        var canClose = await shell.PrepareToCloseAsync(new CloseGuard(_tracker, dialogs));

        Assert.True(canClose);
        Assert.Equal(0, dialogs.Asked);
        Assert.Null(shell.Session);
    }

    [Fact]
    public async Task PrepareToClose_RunningAndOwnerSaysNo_KeepsTheSessionAndTheOperation()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        using var scope = _tracker.Begin("clear faults");

        var canClose = await shell.PrepareToCloseAsync(new CloseGuard(_tracker, new Dialogs(answer: false)));

        Assert.False(canClose);
        Assert.NotNull(shell.Session);
        Assert.False(scope.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task PrepareToClose_RunningAndOwnerSaysYes_CancelsTheOperation_WaitsForIt_ThenDisconnects()
    {
        var shell = Shell(out _);
        await shell.OnSessionOpenedAsync(await _fixture.OpenDemoAsync());
        var scope = _tracker.Begin("clear faults");
        var sawCancel = false;
        var sessionStillOpenWhenOperationEnded = false;
        var operation = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), scope.Token); // fails fast (no cancel within 5 s) instead of hanging the run
            }
            catch (OperationCanceledException)
            {
                sawCancel = true;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken); // the operation needs a moment to record that it was interrupted
            sessionStillOpenWhenOperationEnded = shell.Session is not null;
            scope.Dispose();
        }, TestContext.Current.CancellationToken);

        var canClose = await shell.PrepareToCloseAsync(new CloseGuard(_tracker, new Dialogs(answer: true)));
        await operation;

        Assert.True(canClose);
        Assert.True(sawCancel);
        Assert.True(sessionStillOpenWhenOperationEnded, "the session must stay open until the cancelled operation has finished");
        Assert.False(_tracker.IsBusy);
        Assert.Null(shell.Session);
    }
}
