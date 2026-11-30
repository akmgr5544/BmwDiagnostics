namespace Diag.Knowledge.Model;

/// <summary>User-facing text keyed by language code. English ("en") is required and is the fallback.</summary>
public sealed record LocalizedText(IReadOnlyDictionary<string, string> Values)
{
    public const string English = "en";

    /// <summary>The text in <paramref name="language"/>, or the English text when that language is missing or blank.</summary>
    public string Get(string language) =>
        Values.TryGetValue(language, out var text) && !string.IsNullOrWhiteSpace(text)
            ? text
            : Values.GetValueOrDefault(English) ?? string.Empty;

    public static LocalizedText En(string text) => new(new Dictionary<string, string> { [English] = text });
}
