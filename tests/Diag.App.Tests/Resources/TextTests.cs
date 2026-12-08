using System.Text.RegularExpressions;
using Diag.App.Resources;

namespace Diag.App.Tests.Resources;

public class TextTests
{
    [Fact]
    public void KnownKey_ReturnsTheEnglishText() => Assert.Equal("DriveCheck", Text.Get("App.Title"));

    [Fact]
    public void UnknownKey_ReturnsTheKeyInBrackets_AndDoesNotThrow() =>
        Assert.Equal("[No.Such.Key]", Text.Get("No.Such.Key"));

    [Fact]
    public void Format_FillsPlaceholders() =>
        Assert.Equal("VIN WBA…0001 · gateway 169.254.12.7", Text.Format("Connect.FoundCar", "WBA…0001", "169.254.12.7"));

    [Fact]
    public void Format_UnknownKey_StillDoesNotThrow() =>
        Assert.Equal("[No.Such.Key]", Text.Format("No.Such.Key", "x"));

    [Fact]
    public void EveryKeyUsedInAxamlExistsInTheResources()
    {
        var root = RepoRoot();
        var keys = Directory.EnumerateFiles(Path.Combine(root, "src", "Diag.App"), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\{res:Text\s+([\w.]+)\s*\}").Select(m => (File: f, Key: m.Groups[1].Value)))
            .ToList();

        Assert.NotEmpty(keys); // the main window uses at least two
        var missing = keys.Where(k => Text.Get(k.Key) == $"[{k.Key}]").Select(k => $"{Path.GetFileName(k.File)}: {k.Key}").ToList();
        Assert.Empty(missing);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Diag.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Could not find Diag.slnx above the test output.");
    }
}
