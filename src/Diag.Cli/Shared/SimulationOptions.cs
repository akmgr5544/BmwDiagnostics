using System.CommandLine;
using System.Globalization;
using Diag.Services.Demo;

namespace Diag.Cli.Shared;

/// <summary>Hidden options that set up the simulated car's state, for tests and demos. They only matter with <c>--sim</c>.</summary>
internal sealed class SimulationOptions
{
    // Text, parsed with the invariant culture: the built-in number parsing rejected "11.5" here.
    public Option<string> Volts { get; } = new("--sim-volts")
    {
        Description = "Simulated battery voltage.",
        DefaultValueFactory = _ => "12.6",
        Hidden = true,
    };

    public Option<bool> EngineRunning { get; } = new("--sim-engine-running")
    {
        Description = "Simulate a running engine.",
        Hidden = true,
    };

    public Option<bool> ResetFails { get; } = new("--sim-reset-fails")
    {
        Description = "Simulate a service-reminder reset that doesn't change the values.",
        Hidden = true,
    };

    public Option<bool> CbsUnavailable { get; } = new("--sim-cbs-unavailable")
    {
        Description = "Simulate a car whose service-reminder values can't be read.",
        Hidden = true,
    };

    public void AddTo(Command command)
    {
        command.Options.Add(Volts);
        command.Options.Add(EngineRunning);
        command.Options.Add(ResetFails);
        command.Options.Add(CbsUnavailable);
    }

    /// <summary>Throws <see cref="FormatException"/> for a voltage that isn't a number.</summary>
    public SimulatedVehicleState Read(ParseResult parse)
    {
        var text = parse.GetValue(Volts)!;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var volts)
            ? new SimulatedVehicleState(
                volts, parse.GetValue(EngineRunning), resetWorks: !parse.GetValue(ResetFails), cbsAvailable: !parse.GetValue(CbsUnavailable))
            : throw new FormatException($"'{text}' is not a valid voltage (expected something like 12.6).");
    }
}
