using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Services.Safety;
using Diag.Services.SessionLog;

namespace Diag.Services.Actions;

/// <summary>
/// The one gate every change to the car goes through. In order: log, safety checks, owner questions for anything that
/// couldn't be measured, the read-only preparation, the plain-language summary, the owner's confirmation, the action,
/// and the result in the log. If the audit log can't be written, the action does not run.
/// </summary>
public sealed class GuardedActionRunner(
    UdsClient client,
    SafetyGuard guard,
    SafetyLimits limits,
    IActionPrompt prompt,
    ISessionLog log,
    TimeProvider time)
{
    private const string NothingChanged = "Nothing was changed.";
    private const string CannotRecord = "The activity log can't be written, so nothing was changed.";

    public async Task<RunResult<T>> RunAsync<T>(GuardedAction<T> action, CancellationToken ct)
    {
        var context = new ActionContext(action.Id, prompt, log, time);

        if (!await TryLogAsync(action, LogStep.PreCheck, $"Checking the car before {action.Id}.", ct))
        {
            return Stopped<T>(RunStatus.CouldNotRecord, CannotRecord);
        }

        ActionSummary summary;
        try
        {
            var check = await guard.EvaluateAsync(action.MinimumVolts(limits), ct);
            var measured = check.Measured.Count > 0 ? string.Join("; ", check.Measured) : "nothing could be read";
            if (!await TryLogAsync(action, LogStep.PreCheck, $"Measured: {measured}.", ct))
            {
                return Stopped<T>(RunStatus.CouldNotRecord, CannotRecord);
            }

            // Shown before a refusal is returned and before any question, so a screen can show every check at once.
            await prompt.ShowChecksAsync(check, ct);

            if (check.IsRefused)
            {
                await TryLogAsync(action, LogStep.Result, "Refused: " + string.Join(" ", check.Refusals), ct);
                return new RunResult<T>(RunStatus.RefusedUnsafe, default, check.Refusals);
            }

            foreach (var fact in check.FactsToConfirm)
            {
                var confirmed = await prompt.ConfirmFactAsync(fact, ct);
                var detail = confirmed
                    ? $"Owner confirmed (not measured): {fact.Question}"
                    : $"Owner did not confirm: {fact.Question}";
                if (!await TryLogAsync(action, LogStep.Confirmation, detail, ct))
                {
                    return Stopped<T>(RunStatus.CouldNotRecord, CannotRecord);
                }

                if (!confirmed)
                {
                    return Stopped<T>(RunStatus.NotConfirmed, NothingChanged);
                }
            }

            summary = await action.PrepareAsync(context, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await TryLogAsync(action, LogStep.Result, $"Failed before changing anything: {SafeDetail(ex)}", ct);
            return Stopped<T>(RunStatus.Failed, ex.Message);
        }

        // Only the title is logged: the lines are for the owner and may name fault codes, which never go in the audit log.
        if (!await TryLogAsync(action, LogStep.Summary, $"{summary.Title} ({summary.Lines.Count} lines shown to the owner)", ct))
        {
            return Stopped<T>(RunStatus.CouldNotRecord, CannotRecord);
        }

        if (!summary.NothingToDo)
        {
            var confirmed = await prompt.ConfirmAsync(summary, ct);
            if (!await TryLogAsync(
                    action, LogStep.Confirmation, confirmed ? "Owner confirmed the summary." : "Owner declined the summary.", ct))
            {
                return Stopped<T>(RunStatus.CouldNotRecord, CannotRecord);
            }

            if (!confirmed)
            {
                return Stopped<T>(RunStatus.NotConfirmed, NothingChanged);
            }
        }

        // An action that said there was nothing to change gets a context that refuses every write.
        var write = new WriteContext(client, allowed: !summary.NothingToDo);
        T value;
        try
        {
            value = await action.ExecuteAsync(context, write, ct);
        }
        catch (OperationCanceledException)
        {
            await TryLogAsync(action, LogStep.Interrupted, "Stopped before finishing." + SentNote(write), CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            if (write.UnitsWrittenTo.Count == 0)
            {
                await TryLogAsync(action, LogStep.Result, $"Failed: {SafeDetail(ex)}", ct);
                return Stopped<T>(RunStatus.Failed, ex.Message);
            }

            // The car has been changed, so say so: the owner must not be told only "the connection dropped".
            await TryLogAsync(
                action, LogStep.Result, $"Failed after the car was changed ({SentNote(write).Trim()}): {SafeDetail(ex)}", CancellationToken.None);
            return new RunResult<T>(
                RunStatus.FailedAfterChange,
                default,
                [$"This stopped after the car was changed: {ex.Message}", SentNote(write).Trim() + " Those units may have been cleared."]);
        }

        var recorded = await TryLogAsync(action, LogStep.Result, "Completed.", ct);
        return new RunResult<T>(RunStatus.Completed, value, [], RecordingFailed: !recorded);
    }

    private static string SentNote(WriteContext write) => write.UnitsWrittenTo.Count == 0
        ? ""
        : " A clear was sent, or may have been sent, to: " + string.Join(", ", write.UnitsWrittenTo.Select(u => $"0x{u:X2}")) + ".";

    /// <summary>
    /// What goes in the audit log for an exception. The log is append-only and never holds fault codes, and an
    /// unexpected exception's message could contain one, so only messages of known-safe types are kept.
    /// </summary>
    private static string SafeDetail(Exception ex) => ex is UdsNegativeResponseException or TimeoutException or HsfzException or IOException
        ? ex.Message
        : ex.GetType().Name;

    private static RunResult<T> Stopped<T>(RunStatus status, string message) => new(status, default, [message]);

    private async Task<bool> TryLogAsync<T>(GuardedAction<T> action, LogStep step, string detail, CancellationToken ct)
    {
        try
        {
            await log.AppendAsync(new LogEntry(time.GetUtcNow(), action.Id, step, null, detail), ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }
}
