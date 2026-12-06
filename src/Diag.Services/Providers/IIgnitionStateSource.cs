namespace Diag.Services.Providers;

/// <summary>Reads the ignition and engine state.</summary>
public interface IIgnitionStateSource
{
    /// <summary>The state, or <see cref="IgnitionState.Unknown"/> when it can't be read.</summary>
    ValueTask<IgnitionState> ReadAsync(CancellationToken ct);
}
