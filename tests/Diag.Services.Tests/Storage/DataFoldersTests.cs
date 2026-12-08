using Diag.Services.Storage;

namespace Diag.Services.Tests.Storage;

public class DataFoldersTests
{
    [Fact]
    public void Default_EndsWithDiagInsideTheUserDataFolder() =>
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Diag"),
            DataFolders.Default());

    [Fact]
    public void Demo_IsASubfolderNamedDemo()
    {
        var demo = DataFolders.Demo("/x");

        Assert.Equal(Path.Combine("/x", "demo"), demo);
        Assert.NotEqual("/x", demo);
    }
}
