namespace Diag.Services.Actions;

/// <summary>What an action is about to do, in plain language, shown to the owner before they confirm.</summary>
/// <param name="NothingToDo">True when there is nothing to change: the owner isn't asked to confirm.</param>
public sealed record ActionSummary(string Title, IReadOnlyList<string> Lines, bool NothingToDo = false);
