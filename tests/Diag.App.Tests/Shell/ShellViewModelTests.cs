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
        return new ShellViewModel(connect, session => new OverviewViewModel(session, TimeProvider.System, Diag.App.Features.Settings.DistanceUnit.Kilometres), _tracker);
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
        Assert.Equal([true, false, false, false, false, false], shell.Items.Select(i => i.IsEnabled));
        Assert.Equal(Text.Get("Shell.Connected"), shell.StatusTitle);
        Assert.Equal(Text.Format("Shell.CableLine", "127.0.0.1"), shell.StatusText);
        Assert.Equal(Text.Get("Overview.YourCar"), shell.CarName);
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
