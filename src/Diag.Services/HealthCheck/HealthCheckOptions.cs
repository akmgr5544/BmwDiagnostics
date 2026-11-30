namespace Diag.Services.HealthCheck;

/// <summary>
/// <paramref name="ProbeAllAddresses"/> also tries every address 0x01–0xEF the pack doesn't name (except the
/// functional address 0xDF), waiting only <see cref="ProbeTimeout"/> for each.
/// </summary>
public sealed record HealthCheckOptions(bool ProbeAllAddresses = false)
{
    /// <summary>
    /// How long to wait for a probed address. A real F36 took up to 990 ms to answer 19 02, so 250 ms dropped
    /// working units. Some unfitted addresses are acknowledged by the gateway and then stay silent, so each of
    /// those costs this much time.
    /// </summary>
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromSeconds(1);
}
