namespace Diag.Services.HealthCheck.Model;

/// <summary>The overall result of a health check. Higher values win.</summary>
public enum Verdict
{
    AllClear,
    InfoOnly,
    Incomplete,
    CheckSoon,
    Unknown,
    StopDriving,
}
