using System.CommandLine;
using System.Globalization;
using System.Net;
using Diag.Cli.Shared;
using Diag.Protocols.Hsfz;
using Diag.Services.Demo;
using Diag.Transports.Enet;

namespace Diag.Cli.Features.Discover;

internal sealed class DiscoverCommand(CliConsole console)
{
    public Command Build()
    {
        var timeout = new Option<double>("--timeout")
        {
            Description = "Seconds to wait for cars to answer.",
            DefaultValueFactory = _ => 3,
            // Locale-independent: accept both "0.3" and "0,3" whatever the machine's regional settings.
            CustomParser = result =>
            {
                var text = result.Tokens.Single().Value.Replace(',', '.');
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0)
                {
                    return value;
                }

                result.AddError($"'{result.Tokens.Single().Value}' is not a valid number of seconds.");
                return 0;
            },
        };
        var sim = new Option<bool>("--sim") { Description = "Use a simulated car instead of a real one." };
        var targets = new Option<string[]>("--targets")
        {
            Description = "Ask these host:port endpoints directly instead of broadcasting.",
            Hidden = true,
            AllowMultipleArgumentsPerToken = true,
        };

        var command = new Command("discover", "Find cars connected with an ENET cable.") { timeout, sim, targets };
        command.SetAction(async (parse, ct) =>
        {
            var seconds = TimeSpan.FromSeconds(parse.GetValue(timeout));
            IReadOnlyList<VehicleAnnouncement> found;
            if (parse.GetValue(sim))
            {
                await using var gateway = await SimulatedCar.StartAsync(ct);
                found = await EnetDiscovery.DiscoverAsync([new IPEndPoint(IPAddress.Loopback, gateway.UdpPort)], seconds, ct);
            }
            else if (parse.GetValue(targets) is { Length: > 0 } endpoints)
            {
                found = await EnetDiscovery.DiscoverAsync(endpoints.Select(ParseEndpoint), seconds, ct);
            }
            else
            {
                found = await EnetDiscovery.DiscoverAsync(seconds, ct);
            }

            if (found.Count == 0)
            {
                await console.Error.WriteLineAsync(Program.NoCarMessage);
                return Program.ExitNoCar;
            }

            foreach (var car in found)
            {
                await console.Out.WriteLineAsync(
                    $"Found car VIN {car.Vin} at {car.Address} (gateway 0x{car.GatewayAddress:X2})");
            }

            return Program.ExitOk;
        });
        return command;
    }

    private static IPEndPoint ParseEndpoint(string text)
    {
        var colon = text.LastIndexOf(':');
        return new IPEndPoint(IPAddress.Parse(text[..colon]), int.Parse(text[(colon + 1)..], CultureInfo.InvariantCulture));
    }
}
