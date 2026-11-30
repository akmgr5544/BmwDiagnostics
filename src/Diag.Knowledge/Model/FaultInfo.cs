namespace Diag.Knowledge.Model;

/// <summary>What the pack says about one fault code on one control unit.</summary>
public sealed record FaultInfo(
    byte Module,
    uint Code,
    Severity Severity,
    LocalizedText Title,
    LocalizedText? Meaning,
    LocalizedText? Seriousness,
    IReadOnlyList<LocalizedText> Causes,
    LocalizedText? Advice,
    IReadOnlyList<string> Sources);
