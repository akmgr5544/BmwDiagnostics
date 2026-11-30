using Diag.Knowledge.Model;

namespace Diag.Services.HealthCheck.Model;

/// <summary>Everything one health check found, with the overall verdict.</summary>
/// <param name="CheckedEveryAddress">
/// True when every address was tried (probe), false when only the pack's units were read. Without it the scan can't
/// know about units the pack doesn't name, so it never claims an all-clear.
/// </param>
public sealed record HealthReport(
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    IReadOnlyList<ModuleResult> Modules,
    bool CheckedEveryAddress = false)
{
    /// <summary>
    /// Probed addresses the gateway acknowledged that then never answered: asleep, or not fitted (a real F36 does this
    /// for several unfitted addresses). Listed for the owner, but not counted against completeness.
    /// </summary>
    public IReadOnlyList<byte> SilentAddresses { get; init; } = [];

    /// <summary>Units that exist in the car (everything except <see cref="ModuleStatus.NotPresent"/>).</summary>
    public IEnumerable<ModuleResult> Present => Modules.Where(m => m.Status != ModuleStatus.NotPresent);

    /// <summary>False when a required unit didn't answer or couldn't be read.</summary>
    public bool IsComplete => !Modules.Any(m =>
        !m.Optional && m.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead);

    /// <summary>
    /// The highest verdict that applies: any Stop fault, then any undescribed/Unknown fault, then any Soon fault,
    /// then an incomplete scan (a required unit didn't answer, or not every address was checked), then Info faults.
    /// An unknown never produces AllClear or InfoOnly.
    /// </summary>
    public Verdict Verdict
    {
        get
        {
            var severities = Modules.SelectMany(m => m.Faults).Select(f => f.Severity).ToHashSet();
            if (severities.Contains(Severity.Stop))
            {
                return Verdict.StopDriving;
            }

            if (severities.Contains(Severity.Unknown))
            {
                return Verdict.Unknown;
            }

            if (severities.Contains(Severity.Soon))
            {
                return Verdict.CheckSoon;
            }

            if (!IsComplete || !CheckedEveryAddress)
            {
                return Verdict.Incomplete;
            }

            return severities.Contains(Severity.Info) ? Verdict.InfoOnly : Verdict.AllClear;
        }
    }
}
