using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Services.Actions;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Safety;
using Diag.Services.SessionLog;
using Diag.Services.Snapshots;

namespace Diag.Services.ClearFaults;

/// <summary>
/// Clean clear: read every unit, save the fault list, clear each unit that had faults (UDS 0x14), wait, read every
/// unit again and report what cleared, what came back and what didn't answer. Runs only through
/// <see cref="GuardedActionRunner"/>. The clear is sent only to units that returned faults; a unit that could not be
/// read is never written to.
/// </summary>
public sealed class ClearFaultsAction(
    HealthCheckService health,
    HealthCheckOptions scan,
    IFaultSnapshotStore snapshots,
    ClearOptions options,
    TimeProvider time) : GuardedAction<ClearReport>
{
    public const string ReadinessWarning =
        "Clearing can also reset the engine's emissions-readiness state and its recorded freeze-frame data, so the car may need a drive cycle before it reports \"ready\" again.";

    private HealthReport? _before;

    public override string Id => "clear-faults";

    public override double MinimumVolts(SafetyLimits limits) => limits.ClearFaultsMinVolts;

    public override async Task<ActionSummary> PrepareAsync(ActionContext context, CancellationToken ct)
    {
        var before = _before = await health.RunAsync(scan, progress: null, ct);
        var withFaults = before.Modules.Where(m => m.Status == ModuleStatus.HasFaults).ToList();
        var unread = ClearClassifier.UnreadUnits(before);

        if (withFaults.Count == 0)
        {
            List<string> none = ["No fault codes were found, so nothing needs clearing."];
            none.AddRange(unread.Select(u => $"{UnitName(before, u.Unit)} did not answer, so its fault codes could not be read."));
            return new ActionSummary("Clear fault codes", none, NothingToDo: true);
        }

        var lines = new List<string>();
        foreach (var module in withFaults)
        {
            lines.Add($"{UnitName(module)}: {module.Faults.Count} fault code{(module.Faults.Count == 1 ? "" : "s")}");
            lines.AddRange(module.Faults.Select(f =>
                $"  {f.Info?.Title.Get("en") ?? "Not yet described"} · {f.Dtc.CodeText} ({(f.Dtc.IsActive ? "active" : "stored")})"));
        }

        lines.AddRange(unread.Select(u => $"{UnitName(before, u.Unit)} did not answer and will not be cleared."));
        lines.Add("A copy of this fault list is saved first, and you can delete it later.");
        lines.Add(ReadinessWarning);
        return new ActionSummary("Clear fault codes", lines);
    }

    public override async Task<ClearReport> ExecuteAsync(ActionContext context, WriteContext write, CancellationToken ct)
    {
        var before = _before ?? throw new InvalidOperationException("The fault codes must be read before they are cleared.");
        var toClear = before.Modules.Where(m => m.Status == ModuleStatus.HasFaults).ToList();
        if (toClear.Count == 0)
        {
            return new ClearReport([], [], ClearClassifier.UnreadUnits(before), NothingToClear: true);
        }

        // Saved before the first clear is sent; if it can't be saved, this throws and nothing is written.
        await snapshots.SaveAsync(
            [.. toClear.SelectMany(m => m.Faults.Select(f => new SavedFault(m.Address, f.Dtc.Code, f.Dtc.Status)))], ct);

        var failures = new Dictionary<byte, string>();
        foreach (var module in toClear)
        {
            ct.ThrowIfCancellationRequested();

            // The attempt is recorded BEFORE the clear is sent, and its outcome even if the run is cancelled meanwhile, so
            // a Ctrl+C can't leave a write that nobody recorded.
            await context.LogAsync(LogStep.Action, "Sending clear.", module.Address, ct);
            try
            {
                await write.ClearFaultsAsync(module.Address, ct);
                await context.LogAsync(LogStep.Action, "Clear accepted.", module.Address, CancellationToken.None);
            }
            catch (Exception ex) when (ex is UdsNegativeResponseException or TimeoutException or HsfzException)
            {
                failures[module.Address] = ex.Message;
                await context.LogAsync(LogStep.Action, $"Clear failed: {ex.Message}", module.Address, CancellationToken.None);
            }
        }

        if (options.SettleTime > TimeSpan.Zero)
        {
            await Task.Delay(options.SettleTime, time, ct);
        }

        var after = await health.RunAsync(scan, progress: null, ct);
        var report = ClearClassifier.Classify(before, failures, after);
        await context.LogAsync(
            LogStep.Verification,
            $"{report.Cleared.Count} cleared, {report.CameBack.Count} came back, {report.DidNotRespond.Count} did not respond.",
            ct: ct);
        return report;
    }

    private static string UnitName(ModuleResult module) =>
        module.Module?.Name.Get("en") ?? $"Control unit 0x{module.Address:X2}";

    private static string UnitName(HealthReport report, byte address) =>
        report.Modules.FirstOrDefault(m => m.Address == address) is { } module ? UnitName(module) : $"Control unit 0x{address:X2}";
}
