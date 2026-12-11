using Diag.Knowledge.Model;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;
using Diag.App.Resources;

namespace Diag.App.Features.HealthCheck;

/// <summary>
/// What the app says about a finished report. It is only ever more cautious than the engine: when the engine says all clear
/// but addresses stayed silent and at most one unit (the gateway) answered, nothing of the car was really read, so the app
/// treats the result as incomplete. Fault counts here leave out information-only codes, which are not problems.
/// </summary>
internal static class ReportAssessment
{
    /// <summary>The engine's verdict, or Incomplete when an all-clear (or information-only) result rests on at most the gateway answering.</summary>
    public static Verdict Effective(HealthReport report) =>
        report.Verdict is Verdict.AllClear or Verdict.InfoOnly && report.SilentAddresses.Count > 0
            && report.Modules.Count(m => m.Status is ModuleStatus.Ok or ModuleStatus.HasFaults) <= 1
            ? Verdict.Incomplete
            : report.Verdict;

    /// <summary>Fault codes that are problems (everything except information-only).</summary>
    public static int ProblemCount(HealthReport report) =>
        report.Modules.SelectMany(m => m.Faults).Count(f => f.Severity != Severity.Info);

    public static int InfoCount(HealthReport report) =>
        report.Modules.SelectMany(m => m.Faults).Count(f => f.Severity == Severity.Info);

    /// <summary>The verdict as one sentence; never "No problems found" for an incomplete check.</summary>
    public static string Sentence(HealthReport report)
    {
        if (Effective(report) != Verdict.Incomplete)
        {
            return HealthReportWording.VerdictSentence(report);
        }

        if (!report.IsComplete)
        {
            return Text.Get("Health.Verdict.Incomplete");
        }

        return report.Verdict is Verdict.AllClear or Verdict.InfoOnly
            ? Text.Get("Health.Verdict.RestNotChecked")
            : Text.Get("Health.Verdict.NotEveryAddress");
    }
}
