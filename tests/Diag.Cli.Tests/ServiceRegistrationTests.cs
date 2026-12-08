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

namespace Diag.Cli.Tests;

public class ServiceRegistrationTests
{
    [Fact]
    public void Program_ServiceProvider_ResolvesAllCommandDependencies()
    {
        var services = new ServiceCollection().AddDiagCli(TextWriter.Null, TextWriter.Null);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        foreach (var descriptor in services)
        {
            Assert.NotNull(provider.GetRequiredService(descriptor.ServiceType));
        }

        Assert.Contains(services, d => d.ServiceType == typeof(IDiagSessionFactory));
        Assert.Contains(services, d => d.ServiceType == typeof(IKnowledgePackSource));
        Assert.Contains(services, d => d.ServiceType == typeof(IHealthCheckFactory));
        Assert.Contains(services, d => d.ServiceType == typeof(TimeProvider));
        Assert.Contains(services, d => d.ServiceType == typeof(ScanCommand));
        Assert.Contains(services, d => d.ServiceType == typeof(PackCheckCommand));
        Assert.Contains(services, d => d.ServiceType == typeof(VinCommand));
        Assert.Contains(services, d => d.ServiceType == typeof(DiscoverCommand));
    }

    [Fact]
    public void Program_ServiceProvider_ResolvesClearCommandAndItsPlumbing()
    {
        var services = new ServiceCollection().AddDiagCli(TextWriter.Null, TextWriter.Null);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<ClearCommand>());
        Assert.NotNull(provider.GetRequiredService<CbsResetCommand>());
        Assert.NotNull(provider.GetRequiredService<SnapshotsCommand>());
        Assert.NotNull(provider.GetRequiredService<ICarStoreOpener>());
        Assert.NotNull(provider.GetRequiredService<PackLoading>());
    }

    [Fact]
    public void HealthCheckFactory_CreatesNewServicePerScan()
    {
        using var provider = new ServiceCollection().AddDiagCli(TextWriter.Null, TextWriter.Null).BuildServiceProvider();
        var factory = provider.GetRequiredService<IHealthCheckFactory>();
        var pack = new Diag.Knowledge.Model.KnowledgePack("t", "0.1.0", Diag.Knowledge.Model.LocalizedText.En("t"), false, [], []);
        var client = new Diag.Protocols.Uds.UdsClient(new NullTransport());

        Assert.NotSame(factory.Create(client, pack), factory.Create(client, pack));
    }

    private sealed class NullTransport : Diag.Protocols.Transport.IDiagTransport
    {
        public Task SendAsync(byte source, byte target, ReadOnlyMemory<byte> data, CancellationToken ct) => Task.CompletedTask;

        public Task<Diag.Protocols.Transport.DiagMessage> ReceiveAsync(CancellationToken ct) =>
            Task.FromCanceled<Diag.Protocols.Transport.DiagMessage>(ct);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
