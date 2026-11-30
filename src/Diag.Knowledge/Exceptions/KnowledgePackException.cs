namespace Diag.Knowledge.Exceptions;

/// <summary>A pack could not be loaded. <see cref="Problems"/> lists every problem found, one per line in the message.</summary>
public sealed class KnowledgePackException(IReadOnlyList<string> problems)
    : Exception(string.Join(Environment.NewLine, problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
