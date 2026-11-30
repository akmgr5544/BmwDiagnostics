using Diag.Cli.Features.Discover;
using Diag.Cli.Features.PackCheck;
using Diag.Cli.Features.Scan;
using Diag.Cli.Features.Vin;
using Diag.Cli.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.Cli;

/// <summary>
/// The CLI's composition root. Only the CLI uses a container; the libraries keep plain constructor injection.
/// </summary>
internal static class ServiceRegistration
{
    public static IServiceCollection AddDiagCli(this IServiceCollection services, TextWriter output, TextWriter error)
    {
        services.AddSingleton(new CliConsole(output, error));
        services.AddSingleton(TimeProvider.System);

        services.AddSingleton<IDiagSessionFactory, EnetSessionFactory>();
        services.AddSingleton<CarConnector>();

        services.AddSingleton<IKnowledgePackSource, KnowledgePackSource>();
        services.AddSingleton<IHealthCheckFactory, HealthCheckFactory>();
        services.AddSingleton<ScanReportWriter>();

        services.AddTransient<DiscoverCommand>();
        services.AddTransient<VinCommand>();
        services.AddTransient<ScanCommand>();
        services.AddTransient<PackCheckCommand>();
        return services;
    }
}
