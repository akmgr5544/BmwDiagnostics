namespace Diag.Cli.Tests.Support;

/// <summary>Runs the CLI in-process with captured output, and writes throwaway packs.</summary>
internal static class CliRunner
{
    public static async Task<(int Exit, string Out, string Err)> Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await Program.RunAsync(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Runs the CLI with <paramref name="input"/> as what the owner types at its questions.</summary>
    public static async Task<(int Exit, string Out, string Err)> RunWithInput(string input, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await Program.RunAsync(args, new StringReader(input), output, error);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>The packs shipped next to the CLI, copied to the test output as knowledge/**.</summary>
    public static string ShippedPack(string id) => Path.Combine(AppContext.BaseDirectory, "knowledge", id);

    /// <summary>A pack whose only fault entry has a code without the 0x prefix. Made-up test data.</summary>
    public static string BrokenPack()
    {
        var directory = Path.Combine(Path.GetTempPath(), "diag-cli-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "faults"));
        File.WriteAllText(Path.Combine(directory, "pack.yaml"), """
            schema: 1
            id: broken
            version: 0.1.0
            title: { en: "Broken test pack" }
            demo: false
            """);
        File.WriteAllText(Path.Combine(directory, "modules.yaml"), """
            modules:
              - address: "0x12"
                name: { en: "Engine computer" }
                sources: ["test fixture"]
            """);
        File.WriteAllText(Path.Combine(directory, "faults", "0x12.yaml"), """
            module: "0x12"
            faults:
              - code: "12A4B1"
                severity: info
                title: { en: "Test" }
                sources: ["test fixture"]
            """);
        return directory;
    }
}
