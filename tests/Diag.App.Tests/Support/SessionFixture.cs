using System.Net;
using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Features.Settings;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.Knowledge.Loading;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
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
    public ShellViewModel CreateShell(IOperationTracker tracker, IClipboardService? clipboard = null, IFileSaver? fileSaver = null) => new(
        new ConnectViewModel(new FakeCarFinder(), new FakeAdapterDetector("USB 10/100 LAN"), Opener()),
        session => new OverviewViewModel(session, Time, DistanceUnit.Kilometres),
        tracker,
        (session, navigator) => new Diag.App.Features.HealthCheck.HealthCheckViewModel(session, Time, tracker, navigator, clipboard, fileSaver: fileSaver));

    public async Task<AppSession> OpenDemoAsync()
    {
        var session = await Opener().OpenDemoAsync(CancellationToken.None);
        _sessions.Add(session);
        return session;
    }

    /// <summary>Opens a session to a "real" car on loopback. The first call decides what the car holds: fault codes per unit, and units that never answer.</summary>
    public async Task<AppSession> OpenRealAsync(
        IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? dtcs = null, IReadOnlySet<byte>? silentUnits = null)
    {
        _gateway ??= await VirtualGateway.StartAsync(
            new VirtualCar(CarVin, 0x10, new Dictionary<(byte Ecu, ushort Did), byte[]>(), Dtcs: dtcs, SilentEcus: silentUnits));
        var session = await Opener(new PortRedirectingSessionFactory(_gateway.TcpPort))
            .OpenRealAsync(new VehicleAnnouncement(CarVin, 0x10, null, IPAddress.Loopback), CancellationToken.None);
        _sessions.Add(session);
        return session;
    }

    /// <summary>Switches the simulated car off while a session to it is still open.</summary>
    public async Task StopGatewayAsync()
    {
        if (_gateway is not null)
        {
            await _gateway.DisposeAsync();
            _gateway = null;
        }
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
