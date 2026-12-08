using Diag.Cli.Features.CbsReset;
using Diag.Cli.Features.Clear;
using Diag.Cli.Features.Discover;
using Diag.Cli.Features.PackCheck;
using Diag.Cli.Features.Scan;
using Diag.Cli.Features.Snapshots;
using Diag.Cli.Features.Vin;
using Diag.Cli.Shared;
using Diag.Knowledge.Loading;
using Diag.Services.Connection;
using Diag.Services.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.Cli;

/// <summary>
/// The CLI's composition root. Only the CLI uses a container; the libraries keep plain constructor injection.
/// </summary>
internal static class ServiceRegistration
{
    public static IServiceCollection AddDiagCli(
        this IServiceCollection services, TextWriter output, TextWriter error, TextReader? input = null)
    {
        services.AddSingleton(new CliConsole(output, error, input ?? TextReader.Null));
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IDiagSessionFactory, EnetSessionFactory>();
        services.AddSingleton<CarConnector>();

        services.AddSingleton<IKnowledgePackSource, KnowledgePackSource>();
        services.AddSingleton<PackLoading>();
        services.AddSingleton<ICarStoreOpener, CarStoreOpener>();
        services.AddSingleton<ConsolePrompt>();
        services.AddSingleton<GuardedCommandHost>();
        services.AddSingleton<RetentionApplier>();
        services.AddSingleton<ClearReportWriter>();
        services.AddSingleton<IHealthCheckFactory, HealthCheckFactory>();
        services.AddSingleton<ScanReportWriter>();

        services.AddTransient<DiscoverCommand>();
        services.AddTransient<VinCommand>();
        services.AddTransient<ScanCommand>();
        services.AddTransient<PackCheckCommand>();
        services.AddTransient<ClearCommand>();
        services.AddTransient<CbsResetCommand>();
        services.AddTransient<SnapshotsCommand>();
        return services;
    }
}
