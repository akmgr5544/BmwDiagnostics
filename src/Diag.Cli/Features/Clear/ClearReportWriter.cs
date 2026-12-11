using Diag.Cli.Shared;
using Diag.Knowledge.Model;
using Diag.Services.ClearFaults;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;

namespace Diag.Cli.Features.Clear;

/// <summary>Writes the result of a clear as plain text (English): three honest groups, then one line per fault or unit.</summary>
internal sealed class ClearReportWriter(CliConsole console)
{
    public async Task WriteAsync(ClearReport report, KnowledgePack pack)
    {
        var output = console.Out;

        if (report.NothingToClear)
        {
            await output.WriteLineAsync(report.DidNotRespond.Count == 0
                ? "No fault codes were found, so nothing needed clearing."
                : "No fault codes were found in the control units that answered, so nothing was cleared.");
            await WriteProblemsAsync(report, pack);
            return;
        }

        await output.WriteLineAsync($"Cleared: {report.Cleared.Count}");
        await output.WriteLineAsync($"Came back: {report.CameBack.Count}");
        await output.WriteLineAsync($"Did not respond: {report.DidNotRespond.Count}");

        foreach (var cleared in report.Cleared)
        {
            await output.WriteLineAsync($"  [cleared] {UnitName(pack, cleared.Unit)} · {cleared.Fault.Dtc.CodeText} · {Title(cleared.Fault)}");
        }

        foreach (var returned in report.CameBack)
        {
            var state = HealthReportWording.StateWord(returned.Fault.Dtc);
            var note = returned.Kind switch
            {
                ComebackKind.New => " (new)",
                ComebackKind.BeforeUnknown => " (state before unknown)",
                _ => "",
            };
            await output.WriteLineAsync(
                $"  [came back] {UnitName(pack, returned.Unit)} · {returned.Fault.Dtc.CodeText} · {Title(returned.Fault)} ({state}){note}");
        }

        await WriteProblemsAsync(report, pack);

        if (report.CameBack.Count == 0 && report.DidNotRespond.Count == 0)
        {
            await output.WriteLineAsync(report.Cleared.Count == 1
                ? "The fault code was cleared and none came back."
                : $"All {report.Cleared.Count} fault codes were cleared and none came back.");
        }
    }

    private async Task WriteProblemsAsync(ClearReport report, KnowledgePack pack)
    {
        foreach (var problem in report.DidNotRespond)
        {
            await console.Out.WriteLineAsync($"  [no answer] {UnitName(pack, problem.Unit)}: {problem.Reason}");

            // Faults that were read before but are not confirmed cleared: the owner must be able to see which codes are in doubt.
            foreach (var fault in problem.FaultsBefore)
            {
                await console.Out.WriteLineAsync($"    [not confirmed cleared] {Title(fault)} · {fault.Dtc.CodeText}");
            }
        }
    }

    private static string Title(FoundFault fault) => HealthReportWording.FaultTitle(fault);

    private static string UnitName(KnowledgePack pack, byte unit) =>
        pack.FindModule(unit)?.Name.Get("en") ?? $"Control unit 0x{unit:X2}";
}
