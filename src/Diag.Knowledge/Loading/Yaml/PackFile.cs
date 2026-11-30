namespace Diag.Knowledge.Loading.Yaml;

// YAML DTOs mirror the files exactly. Unknown keys are errors (no IgnoreUnmatchedProperties).

/// <summary><c>pack.yaml</c>.</summary>
internal sealed class PackFile
{
    public int Schema { get; set; }

    public string? Id { get; set; }

    public string? Version { get; set; }

    public Dictionary<string, string>? Title { get; set; }

    public bool Demo { get; set; }
}
