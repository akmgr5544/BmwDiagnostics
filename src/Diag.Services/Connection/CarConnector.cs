using System.Net;
using Diag.Services.Demo;
using Diag.Transports.Enet;

namespace Diag.Services.Connection;

/// <summary>Which car to talk to: the simulator, a known gateway address, or (neither) the first car discovery finds.</summary>
public sealed record CarTarget(bool Simulated, string? Host, int Port, byte TesterAddress);

/// <summary>A session to a car, its gateway address, and the simulator behind it when <c>--sim</c> is used.</summary>
public sealed class CarConnection(DiagSession session, byte gatewayAddress, IAsyncDisposable? simulator = null) : IAsyncDisposable
{
    public DiagSession Session { get; } = session;

    public byte GatewayAddress { get; } = gatewayAddress;

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        if (simulator is not null)
        {
            await simulator.DisposeAsync();
        }
    }
}

/// <summary>Turns a <see cref="CarTarget"/> into an open connection: starts the simulator, connects to a host, or discovers.</summary>
public sealed class CarConnector(IDiagSessionFactory sessions)
{
    public const byte DefaultGatewayAddress = 0x10;
    private static readonly TimeSpan DiscoveryTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Returns null when no car was found by discovery.</summary>
    public async Task<CarConnection?> ConnectAsync(CarTarget target, CancellationToken ct)
    {
        if (target.Simulated)
        {
            var gateway = await SimulatedCar.StartAsync(ct);
            try
            {
                var session = await sessions.OpenAsync(IPAddress.Loopback, gateway.TcpPort, target.TesterAddress, ct);
                return new CarConnection(session, SimulatedCar.GatewayAddress, gateway);
            }
            catch
            {
                await gateway.DisposeAsync();
                throw;
            }
        }

        if (target.Host is { } host)
        {
            var session = await sessions.OpenAsync(IPAddress.Parse(host), target.Port, target.TesterAddress, ct);
            return new CarConnection(session, DefaultGatewayAddress);
        }

        var found = await EnetDiscovery.DiscoverAsync(DiscoveryTimeout, ct);
        if (found.Count == 0)
        {
            return null;
        }

        var car = found[0];
        return new CarConnection(await sessions.OpenAsync(car.Address, target.Port, target.TesterAddress, ct), car.GatewayAddress);
    }
}
