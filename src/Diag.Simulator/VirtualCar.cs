using Diag.Protocols.Uds;

namespace Diag.Simulator;

/// <summary>
/// What the simulated car knows. The gateway always serves its own VIN at DID 0xF190.
/// <paramref name="ResponsePendingCount"/> "busy" answers (7F xx 78) are sent before each real answer.
/// <paramref name="Dtcs"/> are the stored fault codes per control unit (served on 19 02).
/// <paramref name="SilentEcus"/> are control units that acknowledge a request but never answer it.
/// <paramref name="ReraisedAfterClear"/> are codes a unit has again right after it is cleared (a persistent fault).
/// <paramref name="ClearRefusals"/> maps a unit to the negative response code it gives to a clear (<c>7F 14 nrc</c>).
/// <paramref name="SilentAfterClear"/> are units that stop answering once they have been cleared.
/// <paramref name="BusyBeforeAnswer"/> maps a unit to how many requests get "busy" (<c>7F sid 21</c>) before the next one is answered.
/// </summary>
public sealed record VirtualCar(
    string Vin,
    byte GatewayAddress,
    IReadOnlyDictionary<(byte Ecu, ushort Did), byte[]> Dids,
    int ResponsePendingCount = 0,
    IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? Dtcs = null,
    IReadOnlySet<byte>? SilentEcus = null,
    IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? ReraisedAfterClear = null,
    IReadOnlyDictionary<byte, byte>? ClearRefusals = null,
    IReadOnlySet<byte>? SilentAfterClear = null,
    IReadOnlyDictionary<byte, int>? BusyBeforeAnswer = null);
