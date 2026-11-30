namespace Diag.Knowledge.Tests.Support;

/// <summary>Writes pack YAML into a fresh temp directory per test. All content here is made-up test data.</summary>
internal static class TestPacks
{
    public const string MinimalPack = """
        schema: 1
        id: test-pack
        version: 0.1.0
        title: { en: "Test pack" }
        demo: false
        """;

    // Deliberately out of address order; 0x40 omits "optional".
    public const string MinimalModules = """
        modules:
          - address: "0x40"
            name: { en: "Body computer" }
            sources: ["test fixture"]
          - address: "0x12"
            name: { en: "Engine computer", de: "Motorsteuergerät" }
            optional: false
            sources: ["test fixture"]
          - address: "0x63"
            name: { en: "Rear-seat entertainment" }
            optional: true
            sources: ["test fixture"]
        """;

    public const string EngineFaults = """
        module: "0x12"
        faults:
          - code: "0x12A4B1"
            severity: soon
            title: { en: "Exhaust gas sensor reading too low" }
            meaning: { en: "The sensor reports less than expected." }
            seriousness: { en: "Safe to drive for now, but fuel use may rise." }
            causes: [ { en: "Damaged sensor wiring" }, { en: "Worn sensor" } ]
            advice: { en: "Have the sensor and its wiring checked." }
            sources: ["test fixture A", "test fixture B"]
        """;

    public static string Write(string packYaml, string modulesYaml, params (string FileName, string Yaml)[] faults)
    {
        var directory = Path.Combine(Path.GetTempPath(), "diag-knowledge-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "pack.yaml"), packYaml);
        File.WriteAllText(Path.Combine(directory, "modules.yaml"), modulesYaml);
        if (faults.Length > 0)
        {
            var faultsDirectory = Path.Combine(directory, "faults");
            Directory.CreateDirectory(faultsDirectory);
            foreach (var (fileName, yaml) in faults)
            {
                File.WriteAllText(Path.Combine(faultsDirectory, fileName), yaml);
            }
        }

        return directory;
    }
}
