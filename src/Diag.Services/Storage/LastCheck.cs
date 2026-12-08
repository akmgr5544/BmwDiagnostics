using Diag.Services.HealthCheck.Model;

namespace Diag.Services.Storage;

/// <summary>
/// A short summary of the last health check of one car: when, how many units were read, how many faults were found and the
/// verdict. It holds no fault codes, so keeping it needs no care beyond the car file itself.
/// </summary>
public sealed record LastCheck(DateTimeOffset At, int Units, int Faults, Verdict Verdict);
