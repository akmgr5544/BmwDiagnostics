using System.CommandLine;
using Diag.Cli.Features.CbsReset;
using Diag.Cli.Features.Clear;
using Diag.Cli.Features.Discover;
using Diag.Cli.Features.PackCheck;
using Diag.Cli.Features.Scan;
using Diag.Cli.Features.Snapshots;
using Diag.Cli.Features.Vin;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.Cli;

public static class Program
{
    public const int ExitOk = 0;
    public const int ExitUsage = 1;
    public const int ExitNoCar = 2;

    /// <summary>Same number as <see cref="ExitNoCar"/>: both mean "the thing you asked for isn't there".</summary>
    public const int ExitNotFound = 2;
    public const int ExitCommunicationError = 3;
    public const int ExitPackError = 4;
    public const int ExitRefused = 5;

    public const string NoCarMessage = "No car found: is the ignition on? Is the cable in the OBD port under the dashboard?";

    public static Task<int> Main(string[] args) => RunAsync(args, Console.In, Console.Out, Console.Error);

    /// <summary>As <see cref="RunAsync(string[], TextReader, TextWriter, TextWriter)"/>, with nothing for the owner to type (every question gets "no").</summary>
    public static Task<int> RunAsync(string[] args, TextWriter output, TextWriter error) =>
        RunAsync(args, TextReader.Null, output, error);

    /// <summary>Testable entry point and composition root: all command output goes to the given writers, and questions read from <paramref name="input"/>.</summary>
    public static async Task<int> RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error)
    {
        await using var services = new ServiceCollection()
            .AddDiagCli(output, error, input)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var root = new RootCommand("Diagnostics for F/G-series cars over an ENET cable.");
        root.Subcommands.Add(services.GetRequiredService<DiscoverCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<VinCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<ScanCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<PackCheckCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<ClearCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<CbsResetCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<SnapshotsCommand>().Build());
        return await root.Parse(args).InvokeAsync();
    }
}
