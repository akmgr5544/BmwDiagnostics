namespace Diag.Services.HealthCheck;

/// <summary>Reported after each address: <paramref name="Done"/> of <paramref name="Total"/> read, the last one being <paramref name="Address"/>.</summary>
public sealed record HealthCheckProgress(int Done, int Total, byte Address);
