using System.Net;
using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Features.Settings;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.Knowledge.Loading;
using Diag.Protocols.Hsfz;
using Diag.Services.Connection;
using Diag.Services.Storage;
using Diag.Simulator;

namespace Diag.App.Tests.Support;

/// <summary>Opens real sessions against the simulator (the demo car, or a "real" car on loopback) in a throwaway data folder.</summary>
internal sealed class SessionFixture : IAsyncDisposable
{
    public const string CarVin = "WBA00000000000001";

    private readonly List<AppSession> _sessions = [];
    private VirtualGateway? _gateway;

    public SessionFixture(TimeProvider? time = null)
    {
        Time = time ?? TimeProvider.System;
        DataDir = Path.Combine(Path.GetTempPath(), "diag-app-fixture", Guid.NewGuid().ToString("N"));
    }

    public string DataDir { get; }

    public TimeProvider Time { get; }

    private SessionOpener Opener(IDiagSessionFactory? sessions = null) =>
        new(DataDir, sessions ?? new EnetSessionFactory(), new KnowledgePackSource(), new CarStoreOpener(Time), Time);

    /// <summary>A shell wired like the app's (fake car finder and adapter), with the given tracker, over this fixture's data folder.</summary>
    public ShellViewModel CreateShell(IOperationTracker tracker) => new(
        new ConnectViewModel(new FakeCarFinder(), new FakeAdapterDetector("USB 10/100 LAN"), Opener()),
        session => new OverviewViewModel(session, Time, DistanceUnit.Kilometres),
        tracker);

    public async Task<AppSession> OpenDemoAsync()
    {
        var session = await Opener().OpenDemoAsync(CancellationToken.None);
        _sessions.Add(session);
        return session;
    }

    public async Task<AppSession> OpenRealAsync()
    {
        _gateway ??= await VirtualGateway.StartAsync(new VirtualCar(CarVin, 0x10, new Dictionary<(byte Ecu, ushort Did), byte[]>()));
        var session = await Opener(new PortRedirectingSessionFactory(_gateway.TcpPort))
            .OpenRealAsync(new VehicleAnnouncement(CarVin, 0x10, null, IPAddress.Loopback), CancellationToken.None);
        _sessions.Add(session);
        return session;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        if (_gateway is not null)
        {
            await _gateway.DisposeAsync();
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(DataDir))
        {
            Directory.Delete(DataDir, recursive: true);
        }
    }
}
