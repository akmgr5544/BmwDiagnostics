using System.Reflection;
using Diag.Protocols.Uds;
using Diag.Services.Actions;

namespace Diag.Services.Tests.Actions;

/// <summary>
/// The safety gate only works if nothing can write to the car around it. These tests fail when a new way to write
/// appears, so someone has to look at it.
/// </summary>
public class NoBypassTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Diag.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Diag.slnx above the test output.");
    }

    private static string[] FilesContaining(string text) =>
    [
        .. Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains(text, StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Order()!,
    ];

    [Fact]
    public void UdsClient_PublicMethods_AreOnlyTheReadOnes()
    {
        var names = typeof(UdsClient)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .Distinct()
            .Order();

        Assert.Equal(["ReadDataByIdentifierAsync", "ReadDtcsAsync", "ReadVinAsync"], names);
    }

    [Fact]
    public void UdsClient_InternalMethods_AreOnlyTheClearWrite()
    {
        // Internal members are visible to all of Diag.Services, so a generic internal "send any bytes" method would
        // let any code there write to the car around the gate.
        var names = typeof(UdsClient)
            .GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.IsAssembly)
            .Select(m => m.Name)
            .Order();

        Assert.Equal(["ClearDiagnosticInformationAsync"], names);
    }

    [Fact]
    public void ClearMethodName_AppearsOnlyInTheClientAndTheWriteContext() =>
        Assert.Equal(["UdsClient.cs", "WriteContext.cs"], FilesContaining("ClearDiagnosticInformationAsync"));

    [Fact]
    public void WriteContext_IsCreatedOnlyByTheRunner() =>
        Assert.Equal(["GuardedActionRunner.cs"], FilesContaining("new WriteContext("));

    [Fact]
    public void WriteContextAndActionContext_HaveNoPublicConstructors()
    {
        Assert.Empty(typeof(WriteContext).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        Assert.Empty(typeof(ActionContext).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
    }
}
