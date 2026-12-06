namespace Diag.Services.SessionLog;

/// <summary>One line of the audit log. <paramref name="Detail"/> is plain text and never holds fault codes.</summary>
public sealed record LogEntry(DateTimeOffset At, string ActionId, LogStep Step, byte? Unit, string Detail);
