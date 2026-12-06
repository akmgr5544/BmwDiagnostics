namespace Diag.Cli.Tests.Support;

/// <summary>A clock stopped at one moment, for saving a fault list "in the past".</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
