using System.CommandLine;
using Diag.Cli.Features.Discover;
using Diag.Cli.Features.PackCheck;
using Diag.Cli.Features.Scan;
using Diag.Cli.Features.Vin;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.Cli;

public static class Program
{
    public const int ExitOk = 0;
    public const int ExitNoCar = 2;
    public const int ExitCommunicationError = 3;
    public const int ExitPackError = 4;

    public const string NoCarMessage = "No car found: is the ignition on? Is the cable in the OBD port under the dashboard?";

    public static Task<int> Main(string[] args) => RunAsync(args, Console.Out, Console.Error);

    /// <summary>Testable entry point and composition root: all command output goes to the given writers.</summary>
    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        await using var services = new ServiceCollection()
            .AddDiagCli(output, error)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var root = new RootCommand("Diagnostics for F/G-series cars over an ENET cable.");
        root.Subcommands.Add(services.GetRequiredService<DiscoverCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<VinCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<ScanCommand>().Build());
        root.Subcommands.Add(services.GetRequiredService<PackCheckCommand>().Build());
        return await root.Parse(args).InvokeAsync();
    }
}
