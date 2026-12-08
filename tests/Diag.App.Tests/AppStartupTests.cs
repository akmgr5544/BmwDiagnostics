namespace Diag.App.Tests;

/// <summary>Plain tests for start-up rules. No Avalonia, no cleanup that touches the application, so they can't depend on test order.</summary>
public class AppStartupTests
{
    [Theory]
    [InlineData("/somewhere", "/somewhere")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ResolveDataDir_UsesTheVariable_ElseTheSharedDefault(string? variable, string? expected) =>
        Assert.Equal(expected ?? Diag.Services.Storage.DataFolders.Default(), AppStartup.ResolveDataDir(variable));
}
