using Diag.Protocols.Uds;
using Diag.Simulator;

namespace Diag.Services.Demo;

/// <summary>
/// The fake car behind <c>--sim</c>; it matches the demo pack and the approved mockups (made-up data).
/// Engine computer 0x12 has an active fault, body computer 0x40 a stored one, and the optional
/// rear-seat entertainment 0x63 never answers.
/// </summary>
public static class SimulatedCar
{
    public const string Vin = "WBA00000000000001";
    public const byte GatewayAddress = 0x10;

    public static Task<VirtualGateway> StartAsync(CancellationToken ct) =>
        VirtualGateway.StartAsync(
            new VirtualCar(
                Vin,
                GatewayAddress,
                new Dictionary<(byte Ecu, ushort Did), byte[]>(),
                Dtcs: new Dictionary<byte, IReadOnlyList<DtcRecord>>
                {
                    [0x12] = [new DtcRecord(0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed)],
                    [0x40] = [new DtcRecord(0x801C20, DtcStatus.Confirmed)],
                },
                SilentEcus: new HashSet<byte> { 0x63 }),
            ct);
}
