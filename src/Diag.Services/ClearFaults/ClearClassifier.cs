using Diag.Services.HealthCheck.Model;

namespace Diag.Services.ClearFaults;

/// <summary>
/// Sorts what a clear did into cleared, came back and did not respond. A fault is identified by unit and code; a
/// changed status keeps its group. A unit that wasn't read both times is never counted as cleared.
/// </summary>
public static class ClearClassifier
{
    public const string NotReReadReason = "Answered the clear but not the re-read, so its faults are not confirmed cleared.";

    public static ClearReport Classify(
        HealthReport before, IReadOnlyDictionary<byte, string> clearFailures, HealthReport after)
    {
        var cleared = new List<ClearedFault>();
        var cameBack = new List<ReturnedFault>();
        var problems = new List<UnitProblem>();
        var beforeUnits = before.Modules.ToDictionary(m => m.Address);
        var afterUnits = after.Modules.ToDictionary(m => m.Address);

        foreach (var unit in beforeUnits.Keys.Union(afterUnits.Keys).Order())
        {
            beforeUnits.TryGetValue(unit, out var was);
            afterUnits.TryGetValue(unit, out var now);

            if (was?.Status == ModuleStatus.HasFaults)
            {
                if (clearFailures.TryGetValue(unit, out var failure))
                {
                    problems.Add(new UnitProblem(unit, failure, was.Faults));
                }
                else if (!IsRead(now))
                {
                    problems.Add(new UnitProblem(unit, NotReReadReason, was.Faults));
                }
                else
                {
                    // A unit may list the same code twice; each code counts once.
                    var stillThere = now!.Faults.DistinctBy(f => f.Dtc.Code).ToDictionary(f => f.Dtc.Code);
                    foreach (var fault in was.Faults.DistinctBy(f => f.Dtc.Code))
                    {
                        if (stillThere.TryGetValue(fault.Dtc.Code, out var returned))
                        {
                            cameBack.Add(new ReturnedFault(unit, returned, ComebackKind.Persisted));
                        }
                        else
                        {
                            cleared.Add(new ClearedFault(unit, fault));
                        }
                    }

                    var known = was.Faults.Select(f => f.Dtc.Code).ToHashSet();
                    cameBack.AddRange(now.Faults
                        .DistinctBy(f => f.Dtc.Code)
                        .Where(f => !known.Contains(f.Dtc.Code))
                        .Select(f => new ReturnedFault(unit, f, ComebackKind.New)));
                }

                continue;
            }

            if (now?.Status == ModuleStatus.HasFaults)
            {
                var kind = was?.Status == ModuleStatus.Ok ? ComebackKind.New : ComebackKind.BeforeUnknown;
                cameBack.AddRange(now.Faults.DistinctBy(f => f.Dtc.Code).Select(f => new ReturnedFault(unit, f, kind)));
            }
            else if (now is { Optional: false } && now.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead)
            {
                var reason = was?.Status == ModuleStatus.Ok ? "Did not answer the re-read." : "Did not answer.";
                problems.Add(new UnitProblem(unit, reason, []));
            }
        }

        return new ClearReport(cleared, cameBack, problems, NothingToClear: false);
    }

    /// <summary>
    /// For a check that found nothing to clear: the required units that could not be read, so "nothing to clear"
    /// never hides a unit we couldn't look at.
    /// </summary>
    public static IReadOnlyList<UnitProblem> UnreadUnits(HealthReport report) =>
    [
        .. report.Modules
            .Where(m => !m.Optional && m.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead)
            .Select(m => new UnitProblem(m.Address, "Did not answer, so its fault codes could not be read.", [])),
    ];

    private static bool IsRead(ModuleResult? module) =>
        module?.Status is ModuleStatus.Ok or ModuleStatus.HasFaults;
}
