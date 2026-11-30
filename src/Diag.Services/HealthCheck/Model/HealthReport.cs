using Diag.Knowledge.Model;

namespace Diag.Services.HealthCheck.Model;

/// <summary>Everything one health check found, with the overall verdict.</summary>
public sealed record HealthReport(DateTimeOffset StartedAt, TimeSpan Duration, IReadOnlyList<ModuleResult> Modules)
{
    /// <summary>Units that exist in the car (everything except <see cref="ModuleStatus.NotPresent"/>).</summary>
    public IEnumerable<ModuleResult> Present => Modules.Where(m => m.Status != ModuleStatus.NotPresent);

    /// <summary>False when a required unit didn't answer or couldn't be read.</summary>
    public bool IsComplete => !Modules.Any(m =>
        !m.Optional && m.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead);

    /// <summary>
    /// The highest verdict that applies: any Stop fault, then any undescribed/Unknown fault, then any Soon fault,
    /// then an incomplete scan, then Info faults. An unknown never produces AllClear or InfoOnly.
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

            if (!IsComplete)
            {
                return Verdict.Incomplete;
            }

            return severities.Contains(Severity.Info) ? Verdict.InfoOnly : Verdict.AllClear;
        }
    }
}
