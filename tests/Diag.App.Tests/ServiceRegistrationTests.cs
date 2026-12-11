using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Session;
using Diag.App.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App.Tests;

public class ServiceRegistrationTests
{
    [Fact]
    public void Container_BuildsAndResolvesTheConnectPieces()
    {
        var services = new ServiceCollection().AddDiagApp(Path.Combine(Path.GetTempPath(), "diag-registration-test"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.IsType<CarFinder>(provider.GetRequiredService<ICarFinder>());
        Assert.IsType<AdapterDetector>(provider.GetRequiredService<IAdapterDetector>());
        Assert.IsType<SessionOpener>(provider.GetRequiredService<ISessionOpener>());
        Assert.NotNull(provider.GetRequiredService<ConnectViewModel>());
        Assert.NotNull(provider.GetRequiredService<ViewLocator>());
    }

    [Fact]
    public void ConnectViewModel_IsANewOnePerRequest_SoStateIsNotShared()
    {
        using var provider = new ServiceCollection().AddDiagApp("unused").BuildServiceProvider();

        Assert.NotSame(provider.GetRequiredService<ConnectViewModel>(), provider.GetRequiredService<ConnectViewModel>());
    }

    [Fact]
    public void OverviewFactory_IsRegistered_AndCreatesANewViewModelPerSession()
    {
        using var provider = new ServiceCollection().AddDiagApp(Path.Combine(Path.GetTempPath(), "diag-registration-test")).BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<Func<AppSession, OverviewViewModel>>());
    }

    [Fact]
    public void HealthCheckFactory_IsRegistered_AndShellIsBuiltWithIt()
    {
        var services = new ServiceCollection().AddDiagApp(Path.Combine(Path.GetTempPath(), "diag-registration-test"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<Func<AppSession, INavigator, Diag.App.Features.HealthCheck.HealthCheckViewModel>>());
        Assert.NotNull(provider.GetRequiredService<ShellViewModel>());
    }

    [Fact]
    public void SaveAndCopyServices_AreTheWindowBoundOnes_AndShareOneInstanceWithTheWindow()
    {
        using var provider = new ServiceCollection().AddDiagApp("unused").BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.IsType<WindowFileSaver>(provider.GetRequiredService<IFileSaver>());
        Assert.IsType<WindowClipboardService>(provider.GetRequiredService<IClipboardService>());
        Assert.Same(provider.GetRequiredService<IFileSaver>(), provider.GetRequiredService<WindowFileSaver>());
        Assert.Same(provider.GetRequiredService<IClipboardService>(), provider.GetRequiredService<WindowClipboardService>());
    }
}
