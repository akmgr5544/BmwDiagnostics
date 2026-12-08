using Diag.Services.CbsReset;
using Diag.Services.Providers;

namespace Diag.Services.Demo;

/// <summary>
/// What the simulated car reports about its battery, ignition and service reminders. Made-up test values: no real car
/// is read this way until a verified identifier exists (plan 05). The first service-reminder read is "before the
/// reset"; later reads are "after" and show the reset worked, unless <paramref name="resetWorks"/> is false.
/// </summary>
public sealed class SimulatedVehicleState(double volts, bool engineRunning, bool resetWorks = true, bool cbsAvailable = true)
    : IBatteryVoltageSource, IIgnitionStateSource, ICbsSource
{
    /// <summary>The demo car's service values before a reset (made up).</summary>
    public static readonly IReadOnlyList<CbsItem> BeforeReset = [new CbsItem("Test item A", 1500, 60), new CbsItem("Test item B", 9000, 300)];
    private static readonly IReadOnlyList<CbsItem> AfterReset = [new CbsItem("Test item A", 30000, 730), new CbsItem("Test item B", 9000, 300)];

    private int _cbsReads;

    public ValueTask<double?> ReadVoltsAsync(CancellationToken ct) => ValueTask.FromResult<double?>(volts);

    ValueTask<IgnitionState> IIgnitionStateSource.ReadAsync(CancellationToken ct) =>
        ValueTask.FromResult(engineRunning ? IgnitionState.EngineRunning : IgnitionState.OnEngineOff);

    ValueTask<IReadOnlyList<CbsItem>?> ICbsSource.ReadAsync(CancellationToken ct)
    {
        if (!cbsAvailable)
        {
            return ValueTask.FromResult<IReadOnlyList<CbsItem>?>(null);
        }

        return ValueTask.FromResult<IReadOnlyList<CbsItem>?>(_cbsReads++ == 0 || !resetWorks ? BeforeReset : AfterReset);
    }
}
