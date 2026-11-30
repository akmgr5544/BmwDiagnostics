using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.Cli.Features.Scan;

/// <summary>Creates a <see cref="HealthCheckService"/> per scan: it needs a connected client and a loaded pack.</summary>
internal interface IHealthCheckFactory
{
    HealthCheckService Create(UdsClient client, KnowledgePack pack);
}

/// <summary>Builds each <see cref="HealthCheckService"/> with the container's other dependencies (e.g. <see cref="TimeProvider"/>).</summary>
internal sealed class HealthCheckFactory(IServiceProvider services) : IHealthCheckFactory
{
    public HealthCheckService Create(UdsClient client, KnowledgePack pack) =>
        ActivatorUtilities.CreateInstance<HealthCheckService>(services, client, pack);
}
