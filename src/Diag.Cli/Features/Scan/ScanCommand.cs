using System.CommandLine;
using Diag.Cli.Shared;
using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Model;
using Diag.Services.HealthCheck;

namespace Diag.Cli.Features.Scan;

/// <summary><c>diag scan</c>: read-only health check of every control unit, explained from a knowledge pack.</summary>
internal sealed class ScanCommand(
    CliConsole console,
    CarConnector connector,
    IKnowledgePackSource packs,
    IHealthCheckFactory healthChecks,
    ScanReportWriter reportWriter)
{
    public const string DemoPackRefusedMessage = "The demo pack contains made-up data and can't be used with a real car.";

    public Command Build()
    {
        var connection = new ConnectionOptions();
        var probeAll = new Option<bool>("--probe-all") { Description = "Also try every address the pack doesn't name (slower)." };
        var packOption = new Option<string?>("--pack") { Description = "Knowledge pack directory. Defaults to the shipped pack." };

        var command = new Command("scan", "Check every control unit for fault codes (read-only).") { probeAll, packOption };
        connection.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            var simulated = parse.GetValue(connection.Sim);

            // The pack is checked before connecting, so a bad or demo pack never touches a real car.
            KnowledgePack pack;
            try
            {
                pack = packs.Load(parse.GetValue(packOption) ?? packs.DefaultDirectory(simulated));
            }
            catch (KnowledgePackException ex)
            {
                foreach (var problem in ex.Problems)
                {
                    await console.Error.WriteLineAsync(problem);
                }

                return Program.ExitPackError;
            }

            if (pack.IsDemo && !simulated)
            {
                await console.Error.WriteLineAsync(DemoPackRefusedMessage);
                return Program.ExitPackError;
            }

            try
            {
                await using var car = await connector.ConnectAsync(connection.Read(parse), ct);
                if (car is null)
                {
                    await console.Error.WriteLineAsync(Program.NoCarMessage);
                    return Program.ExitNoCar;
                }

                var report = await healthChecks
                    .Create(car.Session.Client, pack)
                    .RunAsync(new HealthCheckOptions(parse.GetValue(probeAll)), progress: null, ct);
                await reportWriter.WriteAsync(report);
                return Program.ExitOk;
            }
            catch (Exception ex) when (CommunicationErrors.IsCommunicationError(ex))
            {
                await console.Error.WriteLineAsync(ex.Message);
                return Program.ExitCommunicationError;
            }
        });
        return command;
    }
}
