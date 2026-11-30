namespace Diag.Services.HealthCheck;

/// <summary>
/// <paramref name="ProbeAllAddresses"/> also tries every address 0x10–0xEF the pack doesn't name (except the
/// functional address 0xDF), waiting only <see cref="ProbeTimeout"/> for each.
/// </summary>
public sealed record HealthCheckOptions(bool ProbeAllAddresses = false)
{
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromMilliseconds(250);
}
