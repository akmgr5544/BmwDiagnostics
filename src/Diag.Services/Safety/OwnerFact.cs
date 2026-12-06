namespace Diag.Services.Safety;

/// <summary>Something the app couldn't measure, so the owner must confirm it. The answer is logged as "confirmed, not measured".</summary>
public sealed record OwnerFact(string Key, string Question);
