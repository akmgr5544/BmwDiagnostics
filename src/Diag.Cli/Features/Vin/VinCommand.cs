using System.CommandLine;
using Diag.Cli.Shared;
using Diag.Services.Connection;

namespace Diag.Cli.Features.Vin;

internal sealed class VinCommand(CliConsole console, CarConnector connector)
{
    public Command Build()
    {
        var connection = new ConnectionOptions();
        var target = new Option<string?>("--target") { Description = "Control unit address in hex. Defaults to the gateway." };

        var command = new Command("vin", "Read the car's VIN.") { target };
        connection.AddTo(command);
        command.SetAction(async (parse, ct) =>
        {
            try
            {
                var carTarget = connection.Read(parse);
                var explicitTarget = parse.GetValue(target) is { } t ? HexAddress.Parse(t) : (byte?)null;

                await using var car = await connector.ConnectAsync(carTarget, ct);
                if (car is null)
                {
                    await console.Error.WriteLineAsync(Program.NoCarMessage);
                    return Program.ExitNoCar;
                }

                var vin = await car.Session.Client.ReadVinAsync(explicitTarget ?? car.GatewayAddress, ct);
                await console.Out.WriteLineAsync($"VIN: {vin}");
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
