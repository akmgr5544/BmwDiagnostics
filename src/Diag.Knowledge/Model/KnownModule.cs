namespace Diag.Knowledge.Model;

/// <summary>A control unit the pack knows by address. Optional units may not be fitted to every car.</summary>
public sealed record KnownModule(byte Address, LocalizedText Name, bool Optional, IReadOnlyList<string> Sources);
