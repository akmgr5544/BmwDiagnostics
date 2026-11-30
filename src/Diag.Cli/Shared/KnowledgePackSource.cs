using Diag.Knowledge.Loading;
using Diag.Knowledge.Model;

namespace Diag.Cli.Shared;

/// <summary>Where knowledge packs come from.</summary>
internal interface IKnowledgePackSource
{
    /// <summary>Loads and validates a pack; throws <see cref="Diag.Knowledge.Exceptions.KnowledgePackException"/> listing every problem.</summary>
    KnowledgePack Load(string directory);

    /// <summary>The shipped pack next to the executable: <c>demo</c> for the simulator, otherwise <c>fg-series</c>.</summary>
    string DefaultDirectory(bool simulated);
}

/// <summary>Packs from disk, with the shipped ones in <c>&lt;app&gt;/knowledge/</c>.</summary>
internal sealed class KnowledgePackSource : IKnowledgePackSource
{
    public KnowledgePack Load(string directory) => KnowledgePackLoader.Load(directory);

    public string DefaultDirectory(bool simulated) =>
        Path.Combine(AppContext.BaseDirectory, "knowledge", simulated ? "demo" : "fg-series");
}
