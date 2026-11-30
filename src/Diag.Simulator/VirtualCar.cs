using Diag.Protocols.Uds;

namespace Diag.Simulator;

/// <summary>
/// What the simulated car knows. The gateway always serves its own VIN at DID 0xF190.
/// <paramref name="ResponsePendingCount"/> "busy" answers (7F xx 78) are sent before each real answer.
/// <paramref name="Dtcs"/> are the stored fault codes per control unit (served on 19 02).
/// <paramref name="SilentEcus"/> are control units that acknowledge a request but never answer it.
/// </summary>
public sealed record VirtualCar(
    string Vin,
    byte GatewayAddress,
    IReadOnlyDictionary<(byte Ecu, ushort Did), byte[]> Dids,
    int ResponsePendingCount = 0,
    IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? Dtcs = null,
    IReadOnlySet<byte>? SilentEcus = null);
