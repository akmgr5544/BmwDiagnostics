using System.Net;
using System.Net.Sockets;
using Diag.App.Session;
using Diag.App.Tests.Support;
using Diag.Knowledge.Loading;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Services.Connection;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Providers;
using Diag.Services.Storage;
using Diag.Simulator;

namespace Diag.App.Tests.Session;

public sealed class SessionOpenerTests : IDisposable
{
    private const string CarVin = "WBA00000000000001";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-session-tests", Guid.NewGuid().ToString("N"));
    private readonly TimeProvider _time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private SessionOpener Opener(IDiagSessionFactory? sessions = null) =>
        new(_dir, sessions ?? new EnetSessionFactory(), new KnowledgePackSource(), new CarStoreOpener(_time), _time);

    private static Task<VirtualGateway> StartCar(string vin = CarVin) => VirtualGateway.StartAsync(
        new VirtualCar(vin, 0x10, new Dictionary<(byte Ecu, ushort Did), byte[]>()));

    private static VehicleAnnouncement Announcement(string vin = CarVin) =>
        new(vin, 0x10, MacAddress: null, IPAddress.Loopback);

    [Fact]
    public async Task OpenDemo_UsesTheDemoFolderDemoPackAndDemoReadings()
    {
        await using var session = await Opener().OpenDemoAsync(Ct());

        Assert.True(session.IsDemo);
        Assert.True(session.Pack.IsDemo);
        Assert.Equal(DataFolders.Demo(_dir), session.DataFolder);
        Assert.Equal(12.6, await session.Voltage.ReadVoltsAsync(Ct()));
        Assert.True(Directory.Exists(Path.Combine(_dir, "demo", "cars")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "cars")), "demo data must never land in the real cars folder");
    }

    [Fact]
    public async Task OpenDemo_SeedsALastCheckOnce()
    {
        LastCheck seeded;
        await using (var first = await Opener().OpenDemoAsync(Ct()))
        {
            seeded = (await first.Store.ReadLastCheckAsync(Ct()))!;
            Assert.Equal(_time.GetUtcNow().AddDays(-12), seeded.At);
            Assert.Equal(new LastCheck(seeded.At, 4, 2, Verdict.CheckSoon), seeded);

            await first.Store.SaveLastCheckAsync(new LastCheck(_time.GetUtcNow(), 9, 0, Verdict.AllClear), Ct());
        }

        await using var second = await Opener().OpenDemoAsync(Ct());

        Assert.Equal(9, (await second.Store.ReadLastCheckAsync(Ct()))!.Units); // not seeded again
    }

    [Fact]
    public async Task OpenReal_UsesTheRealPackAndUnavailableReadings()
    {
        await using var car = await StartCar();

        await using var session = await Opener(new PortRedirectingSessionFactory(car.TcpPort)).OpenRealAsync(Announcement(), Ct());

        Assert.False(session.IsDemo);
        Assert.False(session.Pack.IsDemo);
        Assert.Null(await session.Voltage.ReadVoltsAsync(Ct()));
        Assert.Equal(IgnitionState.Unknown, await session.Ignition.ReadAsync(Ct()));
        Assert.Null(await session.Cbs.ReadAsync(Ct()));
        Assert.True(Directory.Exists(Path.Combine(_dir, "cars")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "demo")), "a real session must never touch the demo folder");
    }

    [Fact]
    public async Task OpenReal_ReadsTheVinFromTheCar_AndMasksIt()
    {
        await using var car = await StartCar();

        // The announcement carries a different VIN: the session must use what the car itself answers.
        await using var session = await Opener(new PortRedirectingSessionFactory(car.TcpPort))
            .OpenRealAsync(Announcement("WBA99999999999999"), Ct());

        Assert.Equal(CarVin, session.Vin);
        Assert.Equal("WBA…0001", session.MaskedVin);
        Assert.DoesNotContain(CarVin, session.MaskedVin);
        Assert.DoesNotContain(CarVin, session.GatewayText);
        Assert.Equal("127.0.0.1", session.GatewayText);
        Assert.Equal(0x10, session.GatewayUnit);
    }

    [Fact]
    public async Task OpenReal_GatewayThatCannotBeReached_ThrowsACommunicationError()
    {
        var closedPort = FreePort();

        var ex = await Record.ExceptionAsync(() =>
            Opener(new PortRedirectingSessionFactory(closedPort)).OpenRealAsync(Announcement(), Ct()));

        Assert.NotNull(ex);
        Assert.True(CommunicationErrors.IsCommunicationError(ex), $"{ex.GetType().Name} is not treated as a communication error");
    }

    [Fact]
    public async Task Dispose_ReleasesTheCarFile_AndASecondDisposeIsHarmless()
    {
        var session = await Opener().OpenDemoAsync(Ct());
        var file = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "demo", "cars"), "*.sqlite"));

        await session.DisposeAsync();
        await session.DisposeAsync();

        File.Delete(file); // would throw if the file were still held open
        Assert.False(File.Exists(file));
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
