using Diag.Services.CbsReset;

namespace Diag.Services.Demo;

/// <summary>
/// The demo car's service values for showing on a screen. Unlike <see cref="SimulatedVehicleState"/> (whose first read is the
/// "before a reset" reading and later reads are "after"), reading this never changes anything: a screen that only displays
/// the values must not use up the guided reset's "before" reading.
/// </summary>
public sealed class DemoServiceDisplay : ICbsSource
{
    public ValueTask<IReadOnlyList<CbsItem>?> ReadAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<CbsItem>?>(SimulatedVehicleState.BeforeReset);
}
