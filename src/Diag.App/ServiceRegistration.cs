using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Features.Settings;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.Knowledge.Loading;
using Diag.Services.Connection;
using Diag.Services.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App;

/// <summary>The app's composition root. Later tasks register their screens and services here.</summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddDiagApp(this IServiceCollection services, string dataDir)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ViewLocator>();
        services.AddSingleton<IOperationTracker, OperationTracker>();
        services.AddSingleton<ShellViewModel>();
        services.AddTransient<MainWindow>();

        // Talking to the car and keeping its data (shared code, also used by the CLI).
        services.AddSingleton<IDiagSessionFactory, EnetSessionFactory>();
        services.AddSingleton<IKnowledgePackSource, KnowledgePackSource>();
        services.AddSingleton<ICarStoreOpener, CarStoreOpener>();
        services.AddSingleton<ISessionOpener>(provider => new SessionOpener(
            dataDir,
            provider.GetRequiredService<IDiagSessionFactory>(),
            provider.GetRequiredService<IKnowledgePackSource>(),
            provider.GetRequiredService<ICarStoreOpener>(),
            provider.GetRequiredService<TimeProvider>()));

        // Connect screen.
        services.AddSingleton<ICarFinder, CarFinder>();
        services.AddSingleton<IAdapterDetector, AdapterDetector>();
        services.AddTransient<ConnectViewModel>();

        // Overview screen: made per session, with the owner's distance unit from the saved settings.
        services.AddSingleton<Func<AppSession, OverviewViewModel>>(provider => session =>
            new OverviewViewModel(session, provider.GetRequiredService<TimeProvider>(), AppSettingsStore.Load(dataDir).Units));
        return services;
    }
}
