using System.CommandLine;
using System.Globalization;
using System.Net;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Transports.Enet;

namespace Diag.Cli.Commands;

internal static class VinCommand
{
    private const byte DefaultGateway = 0x10;

    public static Command Create(TextWriter output, TextWriter error)
    {
        var host = new Option<string?>("--host") { Description = "The car gateway's IP address. Found automatically if omitted." };
        var port = new Option<int>("--port") { DefaultValueFactory = _ => EnetTransport.DefaultPort, Hidden = true };
        var tester = new Option<string>("--tester") { Description = "Tester address in hex.", DefaultValueFactory = _ => "F4" };
        var target = new Option<string?>("--target") { Description = "Control unit address in hex. Defaults to the gateway." };
        var sim = new Option<bool>("--sim") { Description = "Use a simulated car instead of a real one." };

        var command = new Command("vin", "Read the car's VIN.") { host, port, tester, target, sim };
        command.SetAction(async (parse, ct) =>
        {
            try
            {
                var testerAddress = ParseHex(parse.GetValue(tester)!);
                var explicitTarget = parse.GetValue(target) is { } t ? ParseHex(t) : (byte?)null;

                if (parse.GetValue(sim))
                {
                    await using var gateway = await SimulatedCar.StartAsync(ct);
                    return await ReadAsync(IPAddress.Loopback, gateway.TcpPort, testerAddress, explicitTarget ?? DefaultGateway);
                }

                if (parse.GetValue(host) is { } hostText)
                {
                    return await ReadAsync(IPAddress.Parse(hostText), parse.GetValue(port), testerAddress, explicitTarget ?? DefaultGateway);
                }

                var found = await EnetDiscovery.DiscoverAsync(TimeSpan.FromSeconds(3), ct);
                if (found.Count == 0)
                {
                    await error.WriteLineAsync(Program.NoCarMessage);
                    return Program.ExitNoCar;
                }

                var car = found[0];
                return await ReadAsync(car.Address, parse.GetValue(port), testerAddress, explicitTarget ?? car.GatewayAddress);
            }
            catch (Exception ex) when (ex is HsfzException or UdsNegativeResponseException or TimeoutException or FormatException)
            {
                await error.WriteLineAsync(ex.Message);
                return Program.ExitCommunicationError;
            }

            async Task<int> ReadAsync(IPAddress address, int tcpPort, byte testerAddress, byte targetAddress)
            {
                await using var transport = await EnetTransport.ConnectAsync(address, tcpPort, ct);
                var client = new UdsClient(transport, testerAddress);
                var vin = await client.ReadVinAsync(targetAddress, ct);
                await output.WriteLineAsync($"VIN: {vin}");
                return Program.ExitOk;
            }
        });
        return command;
    }

    private static byte ParseHex(string text) =>
        byte.TryParse(text.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"'{text}' is not a valid hex address (expected something like F4).");
}
