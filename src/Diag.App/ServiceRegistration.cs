using Diag.App.Features.Connect;
using Diag.App.Features.HealthCheck;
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

        // Save-as picker and clipboard of the main window: the window attaches itself when it is created.
        services.AddSingleton<WindowFileSaver>();
        services.AddSingleton<IFileSaver>(provider => provider.GetRequiredService<WindowFileSaver>());
        services.AddSingleton<WindowClipboardService>();
        services.AddSingleton<IClipboardService>(provider => provider.GetRequiredService<WindowClipboardService>());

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

        // Health check screen: made per session by the shell, which gives it itself as the navigator.
        services.AddSingleton<Func<AppSession, INavigator, HealthCheckViewModel>>(provider => (session, navigator) =>
            new HealthCheckViewModel(session, provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<IOperationTracker>(), navigator,
                provider.GetService<IClipboardService>(), () => AppSettingsStore.Load(dataDir).ExpertMode, provider.GetService<IFileSaver>()));
        return services;
    }
}
