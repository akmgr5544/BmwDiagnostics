using System.CommandLine;
using Diag.Cli.Commands;

namespace Diag.Cli;

public static class Program
{
    public const int ExitOk = 0;
    public const int ExitNoCar = 2;
    public const int ExitCommunicationError = 3;

    public const string NoCarMessage = "No car found: is the ignition on? Is the cable in the OBD port under the dashboard?";

    public static Task<int> Main(string[] args) => RunAsync(args, Console.Out, Console.Error);

    /// <summary>Testable entry point: all command output goes to the given writers.</summary>
    public static Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        var root = new RootCommand("Diagnostics for F/G-series cars over an ENET cable.");
        root.Subcommands.Add(DiscoverCommand.Create(output, error));
        root.Subcommands.Add(VinCommand.Create(output, error));
        return root.Parse(args).InvokeAsync();
    }
}
