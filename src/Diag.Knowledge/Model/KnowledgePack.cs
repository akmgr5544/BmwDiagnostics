using Diag.Knowledge.Loading;

namespace Diag.Knowledge.Model;

/// <summary>
/// A versioned set of module names and fault explanations. Loaded from YAML by <see cref="KnowledgePackLoader"/>;
/// the public constructor lets tests build packs in code.
/// </summary>
public sealed class KnowledgePack
{
    private readonly Dictionary<byte, KnownModule> _modules;
    private readonly Dictionary<(byte Module, uint Code), FaultInfo> _faults;

    public KnowledgePack(
        string id,
        string version,
        LocalizedText title,
        bool isDemo,
        IEnumerable<KnownModule> modules,
        IEnumerable<FaultInfo> faults)
    {
        Id = id;
        Version = version;
        Title = title;
        IsDemo = isDemo;
        _modules = modules.ToDictionary(m => m.Address);
        _faults = faults.ToDictionary(f => (f.Module, f.Code));
        Modules = [.. _modules.Values.OrderBy(m => m.Address)];
    }

    public string Id { get; }

    public string Version { get; }

    public LocalizedText Title { get; }

    /// <summary>Made-up content for the simulator and screenshots; never used with a real car.</summary>
    public bool IsDemo { get; }

    /// <summary>Known control units, sorted by address.</summary>
    public IReadOnlyList<KnownModule> Modules { get; }

    public int FaultCount => _faults.Count;

    public KnownModule? FindModule(byte address) => _modules.GetValueOrDefault(address);

    public FaultInfo? FindFault(byte module, uint code) => _faults.GetValueOrDefault((module, code));
}
