namespace Diag.Services.Providers;

/// <summary>Reads the car's battery voltage.</summary>
public interface IBatteryVoltageSource
{
    /// <summary>The voltage in volts, or null when it can't be read.</summary>
    ValueTask<double?> ReadVoltsAsync(CancellationToken ct);
}
