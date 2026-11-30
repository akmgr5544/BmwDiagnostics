namespace Diag.Knowledge.Loading.Yaml;

/// <summary><c>modules.yaml</c>.</summary>
internal sealed class ModulesFile
{
    public List<ModuleEntry>? Modules { get; set; }
}

internal sealed class ModuleEntry
{
    public string? Address { get; set; }

    public Dictionary<string, string>? Name { get; set; }

    public bool Optional { get; set; }

    public List<string>? Sources { get; set; }
}
