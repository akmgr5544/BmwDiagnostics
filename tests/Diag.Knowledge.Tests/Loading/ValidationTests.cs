using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Loading;
using static Diag.Knowledge.Tests.Support.TestPacks;

namespace Diag.Knowledge.Tests.Loading;

public class ValidationTests
{
    private static IReadOnlyList<string> Problems(string directory) =>
        Assert.Throws<KnowledgePackException>(() => KnowledgePackLoader.Load(directory)).Problems;

    /// <summary>Asserts that one problem line contains every fragment.</summary>
    private static void AssertProblem(IReadOnlyList<string> problems, params string[] fragments) =>
        Assert.True(
            problems.Any(p => fragments.All(f => p.Contains(f, StringComparison.Ordinal))),
            $"No problem contains [{string.Join(" | ", fragments)}]. Problems:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");

    private const string ModulesWithoutSourceOn0x40 = """
        modules:
          - address: "0x40"
            name: { en: "Body computer" }
            sources: []
          - address: "0x12"
            name: { en: "Engine computer" }
            sources: ["test fixture"]
        """;

    [Fact]
    public void MissingModulesFile_IsReported()
    {
        var directory = Write(MinimalPack, MinimalModules);
        File.Delete(Path.Combine(directory, "modules.yaml"));

        AssertProblem(Problems(directory), "modules.yaml", "missing");
    }

    [Fact]
    public void WrongSchemaVersion_IsReported()
    {
        var directory = Write(MinimalPack.Replace("schema: 1", "schema: 2"), MinimalModules);

        AssertProblem(Problems(directory), "pack.yaml", "schema", "2");
    }

    [Fact]
    public void BadVersionString_IsReported()
    {
        var directory = Write(MinimalPack.Replace("version: 0.1.0", "version: 1.0"), MinimalModules);

        AssertProblem(Problems(directory), "pack.yaml", "version", "\"1.0\"");
    }

    [Fact]
    public void BadAddressHex_IsReported()
    {
        var directory = Write(MinimalPack, MinimalModules.Replace("\"0x40\"", "\"0x1\""));

        AssertProblem(Problems(directory), "modules.yaml", "address", "\"0x1\"");
    }

    [Fact]
    public void BadCodeHex_IsReported()
    {
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults.Replace("\"0x12A4B1\"", "\"12A4B1\"")));

        AssertProblem(Problems(directory), "faults/0x12.yaml", "code", "\"12A4B1\"");
    }

    [Fact]
    public void MissingEnglishTitle_IsReported()
    {
        var faults = EngineFaults.Replace(
            "title: { en: \"Exhaust gas sensor reading too low\" }",
            "title: { de: \"Abgassensor-Wert zu niedrig\" }");
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", faults));

        AssertProblem(Problems(directory), "faults/0x12.yaml, code 0x12A4B1", "\"title\"", "English");
    }

    [Fact]
    public void ModuleWithoutSource_IsReported()
    {
        var directory = Write(MinimalPack, ModulesWithoutSourceOn0x40);

        AssertProblem(Problems(directory), "modules.yaml, module 0x40", "source");
    }

    [Fact]
    public void FaultWithoutSource_IsReported()
    {
        var faults = EngineFaults.Replace("sources: [\"test fixture A\", \"test fixture B\"]", "sources: [\" \"]");
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", faults));

        AssertProblem(Problems(directory), "faults/0x12.yaml, code 0x12A4B1", "source");
    }

    [Fact]
    public void SoonWithoutSeriousness_IsReported()
    {
        var faults = EngineFaults.Replace(
            "    seriousness: { en: \"Safe to drive for now, but fuel use may rise.\" }\n", "");
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", faults));

        Assert.Contains(
            "faults/0x12.yaml, code 0x12A4B1: severity \"soon\" needs \"seriousness\" text",
            Problems(directory));
    }

    [Fact]
    public void UnknownSeverityWord_IsReported()
    {
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults.Replace("severity: soon", "severity: bad")));

        AssertProblem(Problems(directory), "faults/0x12.yaml, code 0x12A4B1", "severity", "\"bad\"");
    }

    [Fact]
    public void DuplicateCodeAcrossTwoFiles_IsReported()
    {
        var directory = Write(
            MinimalPack,
            MinimalModules,
            ("0x12.yaml", EngineFaults),
            ("0x12-more.yaml", EngineFaults));

        // Ordinal order reads 0x12-more.yaml first, so the duplicate is found in 0x12.yaml.
        AssertProblem(Problems(directory), "faults/0x12.yaml, code 0x12A4B1", "duplicate", "faults/0x12-more.yaml");
    }

    [Fact]
    public void FaultFileForUnlistedModule_IsReported()
    {
        var directory = Write(MinimalPack, MinimalModules, ("0x77.yaml", EngineFaults.Replace("module: \"0x12\"", "module: \"0x77\"")));

        AssertProblem(Problems(directory), "faults/0x77.yaml", "0x77", "not listed in modules.yaml");
    }

    [Fact]
    public void MisspeltKey_IsReportedWithLine()
    {
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults.Replace("title:", "titel:")));

        AssertProblem(Problems(directory), "faults/0x12.yaml: line 5:", "\"titel\"");
    }

    [Fact]
    public void YamlSyntaxError_IsReportedWithLine_NotAsYamlException()
    {
        var directory = Write(MinimalPack, "modules:\n  - address: \"0x40\n    name: { en: \"Body\" }\n");

        var problems = Problems(directory);

        AssertProblem(problems, "modules.yaml: line ");
        Assert.DoesNotContain(problems, p => p.Contains("YamlDotNet", StringComparison.Ordinal));
    }

    [Fact]
    public void TwoProblems_BothReported()
    {
        var directory = Write(MinimalPack.Replace("version: 0.1.0", "version: x"), ModulesWithoutSourceOn0x40);

        var problems = Problems(directory);

        AssertProblem(problems, "pack.yaml", "version");
        AssertProblem(problems, "modules.yaml, module 0x40", "source");
    }

    [Fact]
    public void DuplicateKeyInEntry_IsReported()
    {
        // Without this check the second key silently wins: "stop" then "info" loaded as Info.
        var faults = EngineFaults.Replace("severity: soon", "severity: stop\n    severity: info");
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", faults));

        AssertProblem(Problems(directory), "faults/0x12.yaml: line ", "duplicate key \"severity\"");
    }

    [Fact]
    public void EmptyModuleEntry_IsReported_NotNullReference()
    {
        var directory = Write(MinimalPack, MinimalModules + "\n  -\n");

        AssertProblem(Problems(directory), "modules.yaml", "entry 4 is empty");
    }

    [Fact]
    public void EmptyFaultEntry_IsReported_NotNullReference()
    {
        var directory = Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults + "\n  -\n"));

        AssertProblem(Problems(directory), "faults/0x12.yaml", "entry 2 is empty");
    }
}
