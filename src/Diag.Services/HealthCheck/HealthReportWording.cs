using System.Globalization;
using System.Text;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.Services.HealthCheck;

/// <summary>
/// The English sentences of a health report, in one place so the command line and the app say the same thing.
/// A code the pack doesn't describe is "Not yet described"; nothing here ever invents a verdict.
/// </summary>
public static class HealthReportWording
{
    public const string NotYetDescribed = "Not yet described";

    /// <summary>
    /// The overall verdict as one sentence. <paramref name="incompleteHint"/> is appended (after a space) to the
    /// "rest of the car wasn't checked" sentence only; the command line uses it to point at <c>--probe-all</c>.
    /// </summary>
    public static string VerdictSentence(HealthReport report, string? incompleteHint = null) => report.Verdict switch
    {
        Verdict.AllClear => "No problems found.",
        Verdict.InfoOnly => "Only information messages. Nothing needs fixing.",
        Verdict.Incomplete when report.IsComplete => NotEveryAddress(report.Present.Count(), incompleteHint),
        Verdict.Incomplete => "No problems found, but some control units didn't answer.",
        Verdict.CheckSoon => "Get it checked soon.",
        Verdict.Unknown => "Some problems aren't described yet, so we can't say how serious they are. Have them checked.",
        Verdict.StopDriving => "Stop driving and get help.",
        var verdict => throw new ArgumentOutOfRangeException(nameof(report), verdict, null),
    };

    public static string UnitName(ModuleResult module) =>
        module.Module?.Name.Get(LocalizedText.English) ?? $"Control unit 0x{module.Address:X2}";

    public static string FaultTitle(FoundFault fault) =>
        fault.Info?.Title.Get(LocalizedText.English) ?? NotYetDescribed;

    public static string StateWord(DtcRecord dtc) => dtc.IsActive ? "active" : "stored";

    public static string SeverityLabel(Severity severity) => severity.ToString().ToLowerInvariant();

    public static string SilentAddressesLine(IReadOnlyList<byte> addresses)
    {
        var list = string.Join(", ", addresses.Select(a => $"0x{a:X2}"));
        return addresses.Count == 1
            ? $"  [no reply] 1 other address was acknowledged by the gateway but didn't answer (asleep or not fitted): {list}"
            : $"  [no reply] {addresses.Count} other addresses were acknowledged by the gateway but didn't answer (asleep or not fitted): {list}";
    }

    /// <summary>"Checked N control units in S s."</summary>
    public static string CheckedLine(HealthReport report) =>
        $"Checked {report.Present.Count()} control units in {report.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s.";

    public static string FaultLine(ModuleResult module, FoundFault fault) =>
        $"  [{SeverityLabel(fault.Severity)}] {UnitName(module)} · {fault.Dtc.CodeText} · {FaultTitle(fault)} ({StateWord(fault.Dtc)})";

    /// <summary>The line for a unit that didn't answer or couldn't be read; null for any other unit.</summary>
    public static string? UnitProblemLine(ModuleResult module) => module.Status switch
    {
        ModuleStatus.NoReply =>
            $"  [no reply] {UnitName(module)}{(module.Optional ? " (optional, may not be fitted)" : "")}",
        ModuleStatus.CouldNotRead => $"  [couldn't read] {UnitName(module)}: {module.Detail}",
        _ => null,
    };

    /// <summary>
    /// The whole report as plain text for saving or copying. <paramref name="maskedVin"/> must already be masked;
    /// this class never sees a full VIN. <paramref name="verdictSentence"/> replaces the engine's verdict sentence (the app uses it
    /// to say something more cautious, never less).
    /// </summary>
    public static string BuildPlainText(HealthReport report, string maskedVin, string? incompleteHint = null, string? verdictSentence = null)
    {
        var text = new StringBuilder();
        text.AppendLine("Health check report");
        text.AppendLine($"Car: {maskedVin}");
        text.AppendLine($"Date: {report.StartedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)}");
        text.AppendLine(CheckedLine(report));
        text.AppendLine($"Verdict: {verdictSentence ?? VerdictSentence(report, incompleteHint)}");

        foreach (var module in report.Modules)
        {
            foreach (var fault in module.Faults)
            {
                text.AppendLine();
                text.AppendLine(FaultLine(module, fault));
                AppendDetail(text, "What it means", fault.Info?.Meaning);
                AppendDetail(text, "How serious", fault.Info?.Seriousness);
                AppendDetail(text, "What to do", fault.Info?.Advice);
            }
        }

        var problems = report.Modules.Select(UnitProblemLine).Where(line => line is not null).ToList();
        if (problems.Count > 0 || report.SilentAddresses.Count > 0)
        {
            text.AppendLine();
            foreach (var line in problems)
            {
                text.AppendLine(line);
            }

            if (report.SilentAddresses.Count > 0)
            {
                text.AppendLine(SilentAddressesLine(report.SilentAddresses));
            }
        }

        return text.ToString();
    }

    private static void AppendDetail(StringBuilder text, string label, LocalizedText? value)
    {
        var content = value?.Get(LocalizedText.English);
        if (!string.IsNullOrWhiteSpace(content))
        {
            text.AppendLine($"    {label}: {content}");
        }
    }

    /// <summary>Only the pack's units were read: say so instead of an all-clear (most units are outside a small pack).</summary>
    private static string NotEveryAddress(int checkedUnits, string? hint)
    {
        var sentence = $"No problems found in the {checkedUnits} control unit{(checkedUnits == 1 ? "" : "s")} checked, " +
                       "but the rest of the car wasn't checked.";
        return string.IsNullOrWhiteSpace(hint) ? sentence : $"{sentence} {hint}";
    }
}
