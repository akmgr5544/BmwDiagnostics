
using Diag.Services.Providers;

namespace Diag.Services.Tests.Support;

/// <summary>Voltage and ignition readings a test sets by hand.</summary>
internal sealed class FixedReadings(double? volts, IgnitionState ignition) : IBatteryVoltageSource, IIgnitionStateSource
{
    public ValueTask<double?> ReadVoltsAsync(CancellationToken ct) => ValueTask.FromResult(volts);

    ValueTask<IgnitionState> IIgnitionStateSource.ReadAsync(CancellationToken ct) => ValueTask.FromResult(ignition);
}
