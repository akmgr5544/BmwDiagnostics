using System.CommandLine;
using Diag.Cli.Shared;
using Diag.Services.CbsReset;

namespace Diag.Cli.Features.CbsReset;

/// <summary>
/// <c>diag cbs-reset</c>: guides the owner through the car's own service-reminder reset and confirms it by reading
/// the values before and after. Goes through the safety gate (at least 12.2 V).
/// </summary>
internal sealed class CbsResetCommand(CliConsole console, GuardedCommandHost host)
{
    public const string NotConfirmedMessage = "The values did not change, so the reset is not confirmed. Try the steps again.";
    public const string CannotConfirmMessage =
        "CBS reading is not available for this car yet, so I can't confirm the reset. The steps above are all you need to do on the car.";
    // The app itself never changes the car here, but the owner may already have done the reset on the cluster
    // before stopping, so "nothing was changed" would not always be true.
    public const string CancelledMessage =
        "Stopped before the end. The app made no change itself; if you already did the reset on the cluster, it may have taken effect.";

    public Command Build()
    {
        var connection = new ConnectionOptions();
        var store = new StoreOptions();
        var simulation = new SimulationOptions();

        var command = new Command("cbs-reset", "Guide a service-reminder (CBS) reset and confirm it worked (asks first).");
        connection.AddTo(command);
        store.AddTo(command);
        simulation.AddTo(command);
        command.SetAction((parse, ct) => host.RunAsync(connection, store, simulation, parse, async session =>
        {
            var action = new GuidedCbsResetAction(GuardedCommandHost.CbsSourceFor(session.Simulated, simulation, parse));
            var result = await session.Runner.RunAsync(action, ct);
            return await host.ReportAsync(result, WriteReportAsync);
        }, ct));
        return command;
    }

    private async Task WriteReportAsync(CbsResetReport report)
    {
        switch (report.Outcome)
        {
            case CbsOutcome.ResetConfirmed:
                var earlier = report.Before!.ToDictionary(i => i.Name);
                foreach (var now in report.After!.Where(i =>
                             earlier.TryGetValue(i.Name, out var was) && (i.RemainingKm > was.RemainingKm || i.RemainingDays > was.RemainingDays)))
                {
                    var was = earlier[now.Name];
                    await console.Out.WriteLineAsync(
                        $"Service reminder reset confirmed: {now.Name} went from {was.RemainingKm} km / {was.RemainingDays} days to {now.RemainingKm} km / {now.RemainingDays} days.");
                }

                break;
            case CbsOutcome.NotChanged:
                await console.Out.WriteLineAsync(NotConfirmedMessage);
                break;
            case CbsOutcome.CouldNotConfirm:
                await console.Out.WriteLineAsync(CannotConfirmMessage);
                break;
            case CbsOutcome.Cancelled:
                await console.Out.WriteLineAsync(CancelledMessage);
                break;
        }
    }
}
