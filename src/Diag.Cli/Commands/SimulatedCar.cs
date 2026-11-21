using Diag.Simulator;

namespace Diag.Cli.Commands;

/// <summary>The fake car behind <c>--sim</c>.</summary>
internal static class SimulatedCar
{
    public const string Vin = "WBA00000000000001";

    public static Task<VirtualGateway> StartAsync(CancellationToken ct) =>
        VirtualGateway.StartAsync(new VirtualCar(Vin, 0x10, new Dictionary<(byte Ecu, ushort Did), byte[]>()), ct);
}
