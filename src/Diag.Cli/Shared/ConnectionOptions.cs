using System.CommandLine;
using System.Globalization;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Transports.Enet;

namespace Diag.Cli.Shared;

/// <summary>The options every command that talks to a car shares: --host, --port, --tester and --sim.</summary>
internal sealed class ConnectionOptions
{
    public Option<string?> Host { get; } = new("--host") { Description = "The car gateway's IP address. Found automatically if omitted." };

    public Option<int> Port { get; } = new("--port") { DefaultValueFactory = _ => EnetTransport.DefaultPort, Hidden = true };

    public Option<string> Tester { get; } = new("--tester") { Description = "Tester address in hex.", DefaultValueFactory = _ => "F4" };

    public Option<bool> Sim { get; } = new("--sim") { Description = "Use a simulated car instead of a real one." };

    public void AddTo(Command command)
    {
        command.Options.Add(Host);
        command.Options.Add(Port);
        command.Options.Add(Tester);
        command.Options.Add(Sim);
    }

    /// <summary>Throws <see cref="FormatException"/> for a bad tester address.</summary>
    public CarTarget Read(ParseResult parse) =>
        new(parse.GetValue(Sim), parse.GetValue(Host), parse.GetValue(Port), HexAddress.Parse(parse.GetValue(Tester)!));
}

internal static class HexAddress
{
    /// <summary>Parses an address like <c>F4</c> or <c>0xF4</c>.</summary>
    public static byte Parse(string text) =>
        byte.TryParse(text.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"'{text}' is not a valid hex address (expected something like F4).");
}

internal static class CommunicationErrors
{
    /// <summary>Errors that end a command with exit code 3 and a plain message (no stack trace).</summary>
    public static bool IsCommunicationError(Exception ex) =>
        ex is HsfzException or UdsNegativeResponseException or TimeoutException or FormatException;
}
