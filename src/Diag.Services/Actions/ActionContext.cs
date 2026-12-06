
using Diag.Services.SessionLog;

namespace Diag.Services.Actions;

/// <summary>What a running action gets from the runner: the prompt, and a way to write to the audit log.</summary>
public sealed class ActionContext
{
    private readonly string _actionId;
    private readonly ISessionLog _log;
    private readonly TimeProvider _time;

    internal ActionContext(string actionId, IActionPrompt prompt, ISessionLog log, TimeProvider time)
    {
        _actionId = actionId;
        Prompt = prompt;
        _log = log;
        _time = time;
    }

    public IActionPrompt Prompt { get; }

    /// <summary>Appends an entry to the audit log. Never put fault codes in <paramref name="detail"/>. Throws if the log can't be written.</summary>
    public Task LogAsync(LogStep step, string detail, byte? unit = null, CancellationToken ct = default) =>
        _log.AppendAsync(new LogEntry(_time.GetUtcNow(), _actionId, step, unit, detail), ct);
}
