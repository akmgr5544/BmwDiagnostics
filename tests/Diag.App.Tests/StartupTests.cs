using Avalonia;
using Avalonia.Headless.XUnit;
using Diag.App.Resources;
using Diag.App.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Diag.App.Tests;

public class StartupTests
{
    [AvaloniaFact]
    public void App_StartsHeadless_AndTheMainWindowOpens()
    {
        var app = (App)Application.Current!;
        var window = app.Services.GetRequiredService<MainWindow>();

        window.Show();

        Assert.True(window.IsVisible);
        Assert.Equal(Text.Get("App.Title"), window.Title);
        Assert.Equal("DriveCheck", window.Title);
    }
}
