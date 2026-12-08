using System.Net.Sockets;
using Diag.App.Features.Connect;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Tests.Support;
using Diag.Knowledge.Loading;
using Diag.Services.Connection;
using Diag.Services.Storage;

namespace Diag.App.Tests.Features.Connect;

public sealed class ConnectViewModelTests : IDisposable
{
    private const string Vin = "WBA00000000000001";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-connect-tests", Guid.NewGuid().ToString("N"));
    private readonly List<AppSession> _sessions = [];
    private readonly FakeCarFinder _finder = new();

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private FakeSessionOpener Opener() => new(new SessionOpener(
        _dir, new EnetSessionFactory(), new KnowledgePackSource(), new CarStoreOpener(TimeProvider.System), TimeProvider.System));

    private ConnectViewModel Vm(FakeSessionOpener? opener = null, string? adapter = "USB 10/100 LAN")
    {
        var vm = new ConnectViewModel(_finder, new FakeAdapterDetector(adapter), opener ?? Opener());
        vm.SessionOpened += (_, session) => _sessions.Add(session);
        return vm;
    }

    private static string AllExposedText(ConnectViewModel vm) =>
        string.Join("|", [vm.AdapterText, vm.FoundCarText, vm.ErrorText, vm.ErrorDetail, .. vm.Hints]);

    [Fact]
    public async Task Search_OneCarFound_ShowsTheMaskedFoundCard()
    {
        _finder.Cars = [Announcements.Car()];
        var vm = Vm();

        await vm.SearchCommand.ExecuteAsync(null);

        Assert.Equal(ConnectState.Found, vm.State);
        Assert.Equal("VIN WBA…0001 · gateway 169.254.12.7", vm.FoundCarText);
        Assert.DoesNotContain(Vin, AllExposedText(vm));
    }

    [Fact]
    public async Task Search_NoCarFound_ShowsNoCarWithThreeHints()
    {
        var vm = Vm();

        await vm.SearchCommand.ExecuteAsync(null);

        Assert.Equal(ConnectState.NoCar, vm.State);
        Assert.Equal(3, vm.Hints.Count);
        Assert.Equal(Text.Get("Connect.NoCar"), vm.ErrorText);
        Assert.Contains("Nothing was changed", vm.ErrorText);
        Assert.Contains("then search again", vm.ErrorText);
        Assert.True(string.IsNullOrEmpty(vm.ErrorDetail));
        Assert.Null(vm.FoundCarText);
    }

    [Fact]
    public async Task Search_FinderThrowsASocketError_BehavesLikeNoCar_NoCrash()
    {
        _finder.Throws = new SocketException((int)SocketError.AccessDenied);
        var vm = Vm();

        await vm.SearchCommand.ExecuteAsync(null);

        Assert.Equal(ConnectState.NoCar, vm.State);
        Assert.Equal(3, vm.Hints.Count);
    }

    [Fact]
    public async Task Search_Cancelled_ReturnsToReady()
    {
        _finder.Gate = new TaskCompletionSource();
        var vm = Vm();

        var search = vm.SearchCommand.ExecuteAsync(null);
        Assert.Equal(ConnectState.Searching, vm.State);
        vm.CancelCommand.Execute(null);
        await search;

        Assert.Equal(ConnectState.Ready, vm.State);
    }

    [Fact]
    public async Task Search_CanBeRepeatedAfterNoCar()
    {
        var vm = Vm();
        await vm.SearchCommand.ExecuteAsync(null);
        Assert.Equal(ConnectState.NoCar, vm.State);

        _finder.Cars = [Announcements.Car()];
        await vm.SearchCommand.ExecuteAsync(null);

        Assert.Equal(ConnectState.Found, vm.State);
        Assert.Equal(2, _finder.Calls);
    }

    [Fact]
    public async Task Search_WhileSearching_IsIgnored()
    {
        _finder.Gate = new TaskCompletionSource();
        var vm = Vm();

        var first = vm.SearchCommand.ExecuteAsync(null);
        Assert.False(vm.SearchCommand.CanExecute(null));
        vm.SearchCommand.Execute(null); // a second click while searching
        _finder.Gate.SetResult();
        await first;

        Assert.Equal(1, _finder.Calls);
    }

    [Fact]
    public void Adapter_Detected_ShowsTheCableText()
    {
        var vm = Vm(adapter: "USB 10/100 LAN");

        Assert.True(vm.CableDetected);
        Assert.Equal("Cable detected · Ethernet adapter \"USB 10/100 LAN\"", vm.AdapterText);
    }

    [Fact]
    public void Adapter_NotDetected_ShowsThePlugInPrompt()
    {
        var vm = Vm(adapter: null);

        Assert.False(vm.CableDetected);
        Assert.Equal(Text.Get("Connect.NoCable"), vm.AdapterText);
    }

    [Fact]
    public async Task Connect_Success_RaisesSessionOpened_WithTheSession()
    {
        _finder.Cars = [Announcements.Car()];
        var vm = Vm();
        await vm.SearchCommand.ExecuteAsync(null);

        await vm.ConnectCommand.ExecuteAsync(null);

        var session = Assert.Single(_sessions);
        Assert.Equal(Vin, session.Vin);
    }

    [Fact]
    public async Task Connect_CommunicationError_ShowsSafeMessageWithTechnicalDetail_NoSession()
    {
        _finder.Cars = [Announcements.Car()];
        var opener = Opener();
        opener.RealThrows = new TimeoutException("The car did not answer in time.");
        var vm = Vm(opener);
        await vm.SearchCommand.ExecuteAsync(null);

        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.Equal(ConnectState.Failed, vm.State);
        Assert.Contains("Nothing was changed and the car is fine", vm.ErrorText);
        Assert.Contains("then try again", vm.ErrorText);
        Assert.DoesNotContain("The car did not answer in time.", vm.ErrorText);
        Assert.Equal("The car did not answer in time.", vm.ErrorDetail);
        Assert.Equal(3, vm.Hints.Count);
        Assert.Empty(_sessions);
    }

    [Fact]
    public async Task Connect_Failure_FullVinNeverInErrorText()
    {
        _finder.Cars = [Announcements.Car()];
        var opener = Opener();
        opener.RealThrows = new TimeoutException($"Nothing answered for {Vin}.");
        var vm = Vm(opener);
        await vm.SearchCommand.ExecuteAsync(null);

        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.DoesNotContain(Vin, vm.ErrorText);
        Assert.DoesNotContain(Vin, vm.ErrorDetail);
        Assert.Contains("WBA…0001", vm.ErrorDetail);
    }

    [Fact]
    public async Task UseDemo_OpensTheDemoSession_AndRaisesSessionOpened()
    {
        var opener = Opener();
        var vm = Vm(opener);

        await vm.UseDemoCommand.ExecuteAsync(null);

        var session = Assert.Single(_sessions);
        Assert.True(session.IsDemo);
        Assert.Equal(1, opener.DemoCalls);
    }

    [Fact]
    public async Task Connect_DoubleClick_OpensOnlyOneSession()
    {
        _finder.Cars = [Announcements.Car()];
        var opener = Opener();
        opener.RealGate = new TaskCompletionSource();
        var vm = Vm(opener);
        await vm.SearchCommand.ExecuteAsync(null);

        var first = vm.ConnectCommand.ExecuteAsync(null);
        Assert.False(vm.ConnectCommand.CanExecute(null));
        vm.ConnectCommand.Execute(null); // the second click
        opener.RealGate.SetResult();
        await first;

        Assert.Equal(1, opener.RealCalls);
        Assert.Single(_sessions);
    }

    [Fact]
    public async Task Hints_AreHiddenWhenACarWasFoundButConnectFailed()
    {
        _finder.Cars = [Announcements.Car()];
        var opener = Opener();
        opener.RealThrows = new TimeoutException("The car did not answer in time.");
        var vm = Vm(opener);
        await vm.SearchCommand.ExecuteAsync(null);
        await vm.ConnectCommand.ExecuteAsync(null);

        Assert.False(vm.ShowHints);
        Assert.True(vm.ShowConnectFailure);
    }

    [Fact]
    public async Task Hints_AreShownWhenNoCarWasFound()
    {
        _finder.Cars = [];
        var vm = Vm();
        await vm.SearchCommand.ExecuteAsync(null);

        Assert.True(vm.ShowHints);
        Assert.False(vm.ShowConnectFailure);
    }
}
