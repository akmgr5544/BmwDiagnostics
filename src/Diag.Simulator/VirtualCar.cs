namespace Diag.Simulator;

/// <summary>
/// What the simulated car knows. The gateway always serves its own VIN at DID 0xF190.
/// <paramref name="ResponsePendingCount"/> "busy" answers (7F xx 78) are sent before each real answer.
/// </summary>
public sealed record VirtualCar(
    string Vin,
    byte GatewayAddress,
    IReadOnlyDictionary<(byte Ecu, ushort Did), byte[]> Dids,
    int ResponsePendingCount = 0);
