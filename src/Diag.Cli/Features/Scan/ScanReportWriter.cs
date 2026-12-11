using Diag.Cli.Shared;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;

namespace Diag.Cli.Features.Scan;

/// <summary>Prints a health report as plain text (English). The wording lives in <see cref="HealthReportWording"/>.</summary>
internal sealed class ScanReportWriter(CliConsole console)
{
    private const string ProbeAllHint = "Run 'diag scan --probe-all' to check every unit.";

    public async Task WriteAsync(HealthReport report)
    {
        var output = console.Out;
        await output.WriteLineAsync(HealthReportWording.CheckedLine(report));
        await output.WriteLineAsync($"Verdict: {HealthReportWording.VerdictSentence(report, ProbeAllHint)}");

        foreach (var module in report.Modules)
        {
            foreach (var fault in module.Faults)
            {
                await output.WriteLineAsync(HealthReportWording.FaultLine(module, fault));
            }
        }

        foreach (var module in report.Modules)
        {
            if (HealthReportWording.UnitProblemLine(module) is { } line)
            {
                await output.WriteLineAsync(line);
            }
        }

        if (report.SilentAddresses.Count > 0)
        {
            await output.WriteLineAsync(HealthReportWording.SilentAddressesLine(report.SilentAddresses));
        }
    }
}
