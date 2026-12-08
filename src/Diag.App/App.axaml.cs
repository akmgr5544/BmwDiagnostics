using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Diag.App.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App;

public partial class App : Application
{
    /// <summary>The environment variable that overrides the data folder (see <see cref="AppStartup.ResolveDataDir"/>).</summary>
    public const string DataDirVariable = "DIAG_DATA_DIR";

    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Services = AppStartup.Run(this, AppStartup.ResolveDataDir());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
