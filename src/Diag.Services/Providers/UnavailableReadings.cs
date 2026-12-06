using Diag.Services.CbsReset;

namespace Diag.Services.Providers;

/// <summary>
/// The readings for a real car, until a lawful, verified way to read them exists (plan 05): every reading is
/// "can't read", so the owner is asked instead (and a CBS reset can't be confirmed).
/// </summary>
public sealed class UnavailableReadings : IBatteryVoltageSource, IIgnitionStateSource, ICbsSource
{
    public ValueTask<double?> ReadVoltsAsync(CancellationToken ct) => ValueTask.FromResult<double?>(null);

    ValueTask<IgnitionState> IIgnitionStateSource.ReadAsync(CancellationToken ct) =>
        ValueTask.FromResult(IgnitionState.Unknown);

    ValueTask<IReadOnlyList<CbsItem>?> ICbsSource.ReadAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<CbsItem>?>(null);
}
