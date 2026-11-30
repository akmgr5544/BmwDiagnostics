namespace Diag.Knowledge.Loading.Yaml;

/// <summary><c>faults/*.yaml</c>: the fault entries for one module.</summary>
internal sealed class FaultsFile
{
    public string? Module { get; set; }

    public List<FaultEntry>? Faults { get; set; }
}

internal sealed class FaultEntry
{
    public string? Code { get; set; }

    public string? Severity { get; set; }

    public Dictionary<string, string>? Title { get; set; }

    public Dictionary<string, string>? Meaning { get; set; }

    public Dictionary<string, string>? Seriousness { get; set; }

    public List<Dictionary<string, string>>? Causes { get; set; }

    public Dictionary<string, string>? Advice { get; set; }

    public List<string>? Sources { get; set; }
}
