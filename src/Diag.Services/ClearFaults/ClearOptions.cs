namespace Diag.Services.ClearFaults;

/// <summary>How long to wait after clearing before the units are read again, so each has time to settle.</summary>
public sealed record ClearOptions(TimeSpan SettleTime)
{
    public static ClearOptions Default { get; } = new(TimeSpan.FromSeconds(3));
}
