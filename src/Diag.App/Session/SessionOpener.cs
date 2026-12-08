using Diag.Knowledge.Loading;
using Diag.Protocols.Hsfz;
using Diag.Services.CbsReset;
using Diag.Services.Connection;
using Diag.Services.Demo;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Providers;
using Diag.Services.Storage;
using Diag.Transports.Enet;

namespace Diag.App.Session;

/// <summary>Opens sessions: to a real car found on the cable, or to the demo car.</summary>
public interface ISessionOpener
{
    /// <summary>Connects to the car that announced itself, reads its VIN from the car, and opens its data file in the real data folder.</summary>
    Task<AppSession> OpenRealAsync(VehicleAnnouncement car, CancellationToken ct);

    /// <summary>Starts the demo car (the simulator) and opens a session to it. Nothing about it touches the real data folder.</summary>
    Task<AppSession> OpenDemoAsync(CancellationToken ct);
}

public sealed class SessionOpener(
    string dataDir,
    IDiagSessionFactory sessions,
    IKnowledgePackSource packs,
    ICarStoreOpener stores,
    TimeProvider time) : ISessionOpener
{
    private const byte TesterAddress = 0xF4;
    private static readonly TimeSpan SimulatedAnswerTimeout = TimeSpan.FromMilliseconds(300);
    private const int DemoLastCheckDaysAgo = 12;

    private readonly CarConnector _connector = new(sessions);

    public async Task<AppSession> OpenRealAsync(VehicleAnnouncement car, CancellationToken ct)
    {
        var target = new CarTarget(Simulated: false, car.Address.ToString(), EnetTransport.DefaultPort, TesterAddress);
        var connection = await _connector.ConnectAsync(target, ct) ?? throw new TimeoutException("The car did not answer.");

        // No reading of voltage, ignition or service values is verified for real cars yet: the owner is asked instead.
        var unavailable = new UnavailableReadings();
        return await FinishAsync(
            connection, car.GatewayAddress, car.Address.ToString(), isDemo: false, dataDir, packs.DefaultDirectory(simulated: false),
            unavailable, unavailable, unavailable, unavailable, ct);
    }

    public async Task<AppSession> OpenDemoAsync(CancellationToken ct)
    {
        var target = new CarTarget(Simulated: true, Host: null, EnetTransport.DefaultPort, TesterAddress);
        var connection = await _connector.ConnectAsync(target, ct) ?? throw new InvalidOperationException("The demo car did not start.");
        connection.Session.Client.P2 = SimulatedAnswerTimeout;

        var state = new SimulatedVehicleState(volts: 12.6, engineRunning: false);
        return await FinishAsync(
            connection, connection.GatewayAddress, "demo", isDemo: true, DataFolders.Demo(dataDir), packs.DefaultDirectory(simulated: true),
            state, state, state, new DemoServiceDisplay(), ct);
    }

    private async Task<AppSession> FinishAsync(
        CarConnection connection,
        byte gatewayUnit,
        string gatewayText,
        bool isDemo,
        string folder,
        string packDirectory,
        IBatteryVoltageSource voltage,
        IIgnitionStateSource ignition,
        ICbsSource cbs,
        ICbsSource cbsDisplay,
        CancellationToken ct)
    {
        CarStore? store = null;
        try
        {
            var vin = await connection.Session.Client.ReadVinAsync(gatewayUnit, ct);
            store = await stores.OpenAsync(folder, vin, ct);
            var pack = packs.Load(packDirectory);

            if (isDemo && await store.ReadLastCheckAsync(ct) is null)
            {
                // Made-up, like everything in the demo: a check "12 days ago" with 4 units and 2 faults.
                await store.SaveLastCheckAsync(
                    new LastCheck(time.GetUtcNow().AddDays(-DemoLastCheckDaysAgo), Units: 4, Faults: 2, Verdict.CheckSoon), ct);
            }

            return new AppSession(connection, gatewayUnit, vin, gatewayText, isDemo, store, pack, voltage, ignition, cbs, cbsDisplay, folder);
        }
        catch
        {
            if (store is not null)
            {
                await store.DisposeAsync();
            }

            await connection.DisposeAsync();
            throw;
        }
    }
}
