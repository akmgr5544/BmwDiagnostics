using System.Globalization;
using Diag.Cli.Shared;
using Diag.Services.HealthCheck.Model;

namespace Diag.Cli.Features.Scan;

/// <summary>Writes a health report as plain text (English).</summary>
internal sealed class ScanReportWriter(CliConsole console)
{
    public async Task WriteAsync(HealthReport report)
    {
        var output = console.Out;
        var seconds = report.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        await output.WriteLineAsync($"Checked {report.Present.Count()} control units in {seconds} s.");
        await output.WriteLineAsync($"Verdict: {VerdictText(report)}");

        foreach (var module in report.Modules)
        {
            foreach (var fault in module.Faults)
            {
                var severity = fault.Severity.ToString().ToLowerInvariant();
                var title = fault.Info?.Title.Get("en") ?? "Not yet described";
                var state = fault.Dtc.IsActive ? "active" : "stored";
                await output.WriteLineAsync($"  [{severity}] {UnitName(module)} · {fault.Dtc.CodeText} · {title} ({state})");
            }
        }

        foreach (var module in report.Modules)
        {
            switch (module.Status)
            {
                case ModuleStatus.NoReply:
                    var optional = module.Optional ? " (optional, may not be fitted)" : "";
                    await output.WriteLineAsync($"  [no reply] {UnitName(module)}{optional}");
                    break;
                case ModuleStatus.CouldNotRead:
                    await output.WriteLineAsync($"  [couldn't read] {UnitName(module)}: {module.Detail}");
                    break;
            }
        }

        if (report.SilentAddresses.Count > 0)
        {
            await output.WriteLineAsync(SilentAddressesLine(report.SilentAddresses));
        }
    }

    private static string SilentAddressesLine(IReadOnlyList<byte> addresses)
    {
        var list = string.Join(", ", addresses.Select(a => $"0x{a:X2}"));
        return addresses.Count == 1
            ? $"  [no reply] 1 other address was acknowledged by the gateway but didn't answer (asleep or not fitted): {list}"
            : $"  [no reply] {addresses.Count} other addresses were acknowledged by the gateway but didn't answer (asleep or not fitted): {list}";
    }

    private static string UnitName(ModuleResult module) =>
        module.Module?.Name.Get("en") ?? $"Control unit 0x{module.Address:X2}";

    private static string VerdictText(HealthReport report) => report.Verdict switch
    {
        Verdict.AllClear => "No problems found.",
        Verdict.InfoOnly => "Only information messages. Nothing needs fixing.",
        Verdict.Incomplete when report.IsComplete => NotEveryAddressText(report.Present.Count()),
        Verdict.Incomplete => "No problems found, but some control units didn't answer.",
        Verdict.CheckSoon => "Get it checked soon.",
        Verdict.Unknown => "Some problems aren't described yet, so we can't say how serious they are. Have them checked.",
        Verdict.StopDriving => "Stop driving and get help.",
        var verdict => throw new ArgumentOutOfRangeException(nameof(report), verdict, null),
    };

    /// <summary>Only the pack's units were read: say so instead of an all-clear (most units are outside a small pack).</summary>
    private static string NotEveryAddressText(int checkedUnits) =>
        $"No problems found in the {checkedUnits} control unit{(checkedUnits == 1 ? "" : "s")} checked, " +
        "but the rest of the car wasn't checked. Run 'diag scan --probe-all' to check every unit.";
}
