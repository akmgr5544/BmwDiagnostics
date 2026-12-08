using System.CommandLine;
using Diag.Protocols.Uds;
using Diag.Services.Actions;
using Diag.Services.CbsReset;
using Diag.Services.Connection;
using Diag.Services.Providers;
using Diag.Services.Safety;
using Diag.Services.Storage;

namespace Diag.Cli.Shared;

/// <summary>A connected car with the safety gate ready, handed to a command that changes (or guides a change to) the car.</summary>
internal sealed record GuardedSession(UdsClient Client, bool Simulated, CarStore Store, GuardedActionRunner Runner);

/// <summary>
/// The setup every guarded command shares: connect, read the VIN (no VIN, no change), open the car's data file, and
/// build the safety gate. On a real car no reading is verified yet, so every reading is "can't read" and the owner is asked.
/// </summary>
internal sealed class GuardedCommandHost(
    CliConsole console,
    CarConnector connector,
    ICarStoreOpener stores,
    ConsolePrompt prompt)
{
    private static readonly TimeSpan SimulatedAnswerTimeout = TimeSpan.FromMilliseconds(300);

    public async Task<int> RunAsync(
        ConnectionOptions connection,
        StoreOptions store,
        SimulationOptions simulation,
        ParseResult parse,
        Func<GuardedSession, Task<int>> run,
        CancellationToken ct)
    {
        try
        {
            await using var car = await connector.ConnectAsync(connection.Read(parse), ct);
            if (car is null)
            {
                await console.Error.WriteLineAsync(Program.NoCarMessage);
                return Program.ExitNoCar;
            }

            var client = car.Session.Client;
            var simulated = parse.GetValue(connection.Sim);
            if (simulated)
            {
                // The simulator answers at once; a unit that never answers shouldn't make every test wait 2 s per read.
                client.P2 = SimulatedAnswerTimeout;
            }

            string vin;
            try
            {
                vin = await client.ReadVinAsync(car.GatewayAddress, ct);
            }
            catch (Exception ex) when (CommunicationErrors.IsCommunicationError(ex))
            {
                await console.Error.WriteLineAsync("Couldn't read the VIN, so nothing was changed.");
                return Program.ExitCommunicationError;
            }

            await using var carStore = await stores.OpenAsync(store.Read(parse), vin, ct);

            IBatteryVoltageSource voltage;
            IIgnitionStateSource ignition;
            if (simulated)
            {
                var state = simulation.Read(parse);
                voltage = state;
                ignition = state;
            }
            else
            {
                var unavailable = new UnavailableReadings();
                voltage = unavailable;
                ignition = unavailable;
            }

            var runner = new GuardedActionRunner(
                client, new SafetyGuard(voltage, ignition), new SafetyLimits(), prompt, carStore, TimeProvider.System);
            return await run(new GuardedSession(client, simulated, carStore, runner));
        }
        catch (Exception ex) when (CommunicationErrors.IsCommunicationError(ex))
        {
            await console.Error.WriteLineAsync(ex.Message);
            return Program.ExitCommunicationError;
        }
    }

    /// <summary>The CBS reading for this run: the simulated car's, or "not available" for a real car.</summary>
    public static ICbsSource CbsSourceFor(bool simulated, SimulationOptions simulation, ParseResult parse) =>
        simulated ? simulation.Read(parse) : new UnavailableReadings();

    /// <summary>Turns a run result into output and an exit code: 0 when it completed, 5 when nothing was changed, 3 on failure (also when it failed after the car was changed).</summary>
    public async Task<int> ReportAsync<T>(RunResult<T> result, Func<T, Task> onCompleted, string? afterChangeHint = null)
    {
        switch (result.Status)
        {
            case RunStatus.Completed:
                await onCompleted(result.Value!);
                if (result.RecordingFailed)
                {
                    await console.Error.WriteLineAsync("Warning: the final entry couldn't be written to the activity log.");
                }

                return Program.ExitOk;
            case RunStatus.NotConfirmed:
                await WriteAsync(console.Out, result.Messages);
                return Program.ExitRefused;
            case RunStatus.Failed:
                await WriteAsync(console.Error, result.Messages);
                return Program.ExitCommunicationError;
            case RunStatus.FailedAfterChange:
                await WriteAsync(console.Error, result.Messages);
                if (afterChangeHint is not null)
                {
                    await console.Error.WriteLineAsync(afterChangeHint);
                }

                return Program.ExitCommunicationError;
            default:
                await WriteAsync(console.Error, result.Messages);
                return Program.ExitRefused;
        }
    }

    private static async Task WriteAsync(TextWriter writer, IReadOnlyList<string> messages)
    {
        foreach (var message in messages)
        {
            await writer.WriteLineAsync(message);
        }
    }
}
