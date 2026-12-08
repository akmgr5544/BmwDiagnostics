using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.ComponentModel;
using Diag.App.Shell;

namespace Diag.App.Tests.Shell;

public class ViewLocatorTests
{
    private sealed class NoSuchViewModel : ObservableObject;

    [Fact]
    public void Match_OnlyForViewModels()
    {
        var locator = new ViewLocator();

        Assert.True(locator.Match(new NoSuchViewModel()));
        Assert.False(locator.Match("not a view model"));
        Assert.False(locator.Match(null));
    }

    [AvaloniaFact]
    public void Build_ViewModelWithoutAView_ShowsItsTypeName_NoCrash()
    {
        var control = new ViewLocator().Build(new NoSuchViewModel());

        var text = Assert.IsType<TextBlock>(control);
        Assert.Contains("NoSuchViewModel", text.Text);
    }
}
