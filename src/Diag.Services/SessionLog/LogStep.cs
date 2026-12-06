namespace Diag.Services.SessionLog;

/// <summary>Which step of an action a log entry records.</summary>
public enum LogStep
{
    PreCheck,
    Summary,
    Confirmation,
    Action,
    Verification,
    Result,
    Snapshot,
    Interrupted,
}
