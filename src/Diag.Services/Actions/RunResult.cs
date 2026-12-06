namespace Diag.Services.Actions;

public enum RunStatus
{
    /// <summary>The action ran to the end.</summary>
    Completed,

    /// <summary>A safety check failed. Nothing was changed.</summary>
    RefusedUnsafe,

    /// <summary>The owner said no. Nothing was changed.</summary>
    NotConfirmed,

    /// <summary>The audit log couldn't be written, so the action did not run.</summary>
    CouldNotRecord,

    /// <summary>Something went wrong while preparing or running the action, before anything was sent to the car.</summary>
    Failed,

    /// <summary>
    /// Something went wrong after a change had been sent to the car. Some changes may already be in effect: the result's
    /// messages say which units.
    /// </summary>
    FailedAfterChange,
}

/// <summary>The outcome of a guarded action. <paramref name="Messages"/> are plain-language lines for the owner.</summary>
/// <param name="RecordingFailed">True when the action ran but its final log entry couldn't be written.</param>
public sealed record RunResult<T>(RunStatus Status, T? Value, IReadOnlyList<string> Messages, bool RecordingFailed = false);
