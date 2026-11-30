using Diag.Knowledge.Model;
using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.Services.HealthCheck;

/// <summary>
/// Read-only health check: reads the fault list of every control unit the pack names (and, optionally, every other
/// address), one at a time on one connection, and joins each code with the pack's explanation.
/// </summary>
public sealed class HealthCheckService(UdsClient client, KnowledgePack pack, TimeProvider? time = null)
{
    /// <summary>
    /// 0x01, not 0x10: a real F36 has units at 0x01 (with active faults) and 0x0D, which a 0x10–0xEF probe missed.
    /// </summary>
    private const byte FirstEcuAddress = 0x01;
    private const byte LastEcuAddress = 0xEF;
    private const byte FunctionalAddress = 0xDF;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<HealthReport> RunAsync(
        HealthCheckOptions options, IProgress<HealthCheckProgress>? progress, CancellationToken ct)
    {
        var startedAt = _time.GetUtcNow();
        var started = _time.GetTimestamp();

        var probes = options.ProbeAllAddresses ? ProbeAddresses() : [];
        var total = pack.Modules.Count + probes.Count;
        var done = 0;
        var results = new List<ModuleResult>(total);
        var silent = new List<byte>();

        foreach (var module in pack.Modules)
        {
            results.Add((await ReadAsync(module.Address, module, firstResponseTimeout: null, ct)).Result);
            progress?.Report(new HealthCheckProgress(++done, total, module.Address));
        }

        foreach (var address in probes)
        {
            // Not present: left out. Silent without ever starting to answer: listed as asleep-or-not-fitted.
            // Anything else proved a unit exists (including "response pending" then silence) and stays in the report.
            var (result, startedAnswering) = await ReadAsync(address, module: null, options.ProbeTimeout, ct);
            if (result.Status == ModuleStatus.NoReply && !startedAnswering)
            {
                silent.Add(address);
            }
            else if (result.Status != ModuleStatus.NotPresent)
            {
                results.Add(result);
            }

            progress?.Report(new HealthCheckProgress(++done, total, address));
        }

        return new HealthReport(
            startedAt,
            _time.GetElapsedTime(started),
            [.. results.OrderBy(r => r.Address)],
            CheckedEveryAddress: options.ProbeAllAddresses)
        {
            SilentAddresses = silent,
        };
    }

    /// <summary>Every ECU address the pack doesn't name, except the functional address.</summary>
    private List<byte> ProbeAddresses()
    {
        var known = pack.Modules.Select(m => m.Address).ToHashSet();
        var addresses = new List<byte>();
        for (var address = FirstEcuAddress; address <= LastEcuAddress; address++)
        {
            if (address != FunctionalAddress && !known.Contains(address))
            {
                addresses.Add(address);
            }
        }

        return addresses;
    }

    /// <summary>Reads one unit. <c>StartedAnswering</c> is true when it sent "response pending" before going silent.</summary>
    private async Task<(ModuleResult Result, bool StartedAnswering)> ReadAsync(byte address, KnownModule? module, TimeSpan? firstResponseTimeout, CancellationToken ct)
    {
        try
        {
            var dtcs = firstResponseTimeout is { } timeout
                ? await client.ReadDtcsAsync(address, timeout, ct)
                : await client.ReadDtcsAsync(address, ct);

            if (dtcs.Count == 0)
            {
                return Result(ModuleStatus.Ok);
            }

            FoundFault[] faults = [.. dtcs.Select(dtc => new FoundFault(dtc, pack.FindFault(address, dtc.Code)))];
            return Result(ModuleStatus.HasFaults, faults);
        }
        catch (UdsResponsePendingTimeoutException ex)
        {
            return (Result(ModuleStatus.NoReply, detail: ex.Message).Result, true);
        }
        catch (TimeoutException)
        {
            return Result(ModuleStatus.NoReply);
        }
        catch (HsfzException ex) when (ex.Control == HsfzControlWord.IncorrectDestinationAddress)
        {
            return Result(ModuleStatus.NotPresent);
        }
        catch (Exception ex) when (ex is UdsNegativeResponseException or FormatException)
        {
            return Result(ModuleStatus.CouldNotRead, detail: ex.Message);
        }

        (ModuleResult Result, bool StartedAnswering) Result(
            ModuleStatus status, IReadOnlyList<FoundFault>? faults = null, string? detail = null) =>
            (new ModuleResult(address, module, status, faults ?? [], detail), false);
    }
}
