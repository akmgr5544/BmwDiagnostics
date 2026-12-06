using System.Globalization;
using Diag.Services.Providers;

namespace Diag.Services.Safety;

/// <summary>
/// Checks battery voltage and ignition state before a write. A reading that can't be taken is never assumed fine:
/// it becomes a question for the owner.
/// </summary>
public sealed class SafetyGuard(IBatteryVoltageSource voltage, IIgnitionStateSource ignition)
{
    public async Task<GuardResult> EvaluateAsync(double minVolts, CancellationToken ct)
    {
        var refusals = new List<string>();
        var facts = new List<OwnerFact>();
        var measured = new List<string>();

        var volts = await voltage.ReadVoltsAsync(ct);
        if (volts is { } v && double.IsFinite(v) && v > 0)
        {
            measured.Add($"Battery {Format(v)} V");
            if (v < minVolts)
            {
                refusals.Add(
                    $"Battery voltage is {Format(v)} V; at least {Format(minVolts)} V is needed. Connect a battery charger and try again.");
            }
        }
        else
        {
            facts.Add(new OwnerFact("charger", "Can't read the battery voltage. Is a battery charger connected?"));
        }

        switch (await ignition.ReadAsync(ct))
        {
            case IgnitionState.OnEngineOff:
                measured.Add("Ignition on, engine off");
                break;
            case IgnitionState.EngineRunning:
                refusals.Add("The engine is running. Switch the engine off, keep the ignition on, and try again.");
                break;
            case IgnitionState.Off:
                refusals.Add("The ignition is off. Switch the ignition on (engine off) and try again.");
                break;
            default:
                facts.Add(new OwnerFact("ignition", "Can't tell the ignition state. Is the ignition on with the engine off?"));
                break;
        }

        return new GuardResult(refusals, facts, measured);
    }

    private static string Format(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
