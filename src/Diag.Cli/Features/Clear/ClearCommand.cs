using System.CommandLine;
using Diag.Cli.Features.Scan;
using Diag.Cli.Shared;
using Diag.Services.ClearFaults;
using Diag.Services.HealthCheck;

namespace Diag.Cli.Features.Clear;

/// <summary>
/// <c>diag clear</c>: clears the stored fault codes of every unit that has some. This changes the car, so it goes
/// through the safety gate: checks, a plain-language summary, and the owner's confirmation.
/// </summary>
internal sealed class ClearCommand(
    PackLoading packLoading,
    IHealthCheckFactory healthChecks,
    GuardedCommandHost host,
    RetentionApplier retention,
    ClearReportWriter reportWriter)
{
    public Command Build()
    {
        var connection = new ConnectionOptions();
        var store = new StoreOptions();
        var simulation = new SimulationOptions();
        var probeAll = new Option<bool>("--probe-all") { Description = "Also try every address the pack doesn't name (slower)." };
        var packOption = new Option<string?>("--pack") { Description = "Knowledge pack directory. Defaults to the shipped pack." };

        var command = new Command("clear", "Clear the stored fault codes (changes the car; asks first).") { probeAll, packOption };
        connection.AddTo(command);
        store.AddTo(command);
        simulation.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            // The pack is checked before connecting, so a bad or demo pack never touches a real car.
            var (pack, packExit) = await packLoading.TryLoadAsync(parse.GetValue(packOption), parse.GetValue(connection.Sim));
            if (pack is null)
            {
                return packExit;
            }

            // Old saved fault lists are deleted first if the owner turned automatic deletion on.
            await retention.ApplyAsync(store.Read(parse), ct);

            return await host.RunAsync(connection, store, simulation, parse, async session =>
            {
                var settle = session.Simulated ? TimeSpan.Zero : ClearOptions.Default.SettleTime;
                var action = new ClearFaultsAction(
                    healthChecks.Create(session.Client, pack),
                    new HealthCheckOptions(parse.GetValue(probeAll)),
                    session.Store,
                    new ClearOptions(settle),
                    TimeProvider.System);

                var result = await session.Runner.RunAsync(action, ct);
                return await host.ReportAsync(
                    result,
                    report => reportWriter.WriteAsync(report, pack),
                    afterChangeHint: "A copy of the earlier fault list was saved: see 'diag snapshots list'. Run 'diag scan --probe-all' to see the car's current state.");
            }, ct);
        });
        return command;
    }
}
