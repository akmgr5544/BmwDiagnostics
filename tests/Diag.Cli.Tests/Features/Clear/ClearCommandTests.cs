using Diag.Protocols.Uds;
using Diag.Services.ClearFaults;
using static Diag.Cli.Tests.Support.CliRunner;
using Diag.Services.SessionLog;
using Diag.Services.Snapshots;
using Diag.Services.Storage;

namespace Diag.Cli.Tests.Features.Clear;

public sealed class ClearCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-cli-clear-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    private Task<(int Exit, string Out, string Err)> ClearAsync(string input, params string[] extra) =>
        RunWithInput(input, ["clear", "--sim", "--data-dir", _dir, .. extra]);

    /// <summary>The saved fault lists in the single car file the command created.</summary>
    private async Task<IReadOnlyList<FaultSnapshot>> SavedListsAsync()
    {
        var file = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "cars"), "*.sqlite"));
        await using var store = await CarStore.OpenExistingAsync(file, TimeProvider.System, Ct());
        return await store.ListAsync(Ct());
    }

    [Fact]
    public async Task Clear_Sim_Confirmed_ClearsBothUnits_Exit0()
    {
        var (exit, output, error) = await ClearAsync("y\n");

        Assert.True(exit == 0, error);
        Assert.Contains("Continue? [y/N]", output);
        Assert.Contains(ClearFaultsAction.ReadinessWarning, output);
        Assert.Contains("Cleared: 2", output);
        Assert.Contains("Came back: 0", output);
        Assert.Contains("Did not respond: 0", output);
        Assert.Contains("All 2 fault codes were cleared and none came back.", output);
        var saved = Assert.Single(await SavedListsAsync());
        Assert.Equal(2, saved.Faults.Count);
        Assert.Contains(saved.Faults, f => f.Unit == 0x12 && f.Code == 0x12A4B1 && f.Status.HasFlag(DtcStatus.TestFailed));
    }

    [Fact]
    public async Task Clear_Sim_Declined_NothingChanged_Exit5()
    {
        var (exit, output, _) = await ClearAsync("n\n");

        Assert.Equal(5, exit);
        Assert.Contains("Nothing was changed.", output);
        Assert.DoesNotContain("Cleared:", output);
        Assert.Empty(await SavedListsAsync());
    }

    [Fact]
    public async Task Clear_InputEnds_CountsAsNo_Exit5()
    {
        var (exit, output, _) = await ClearAsync("");

        Assert.Equal(5, exit);
        Assert.Contains("Nothing was changed.", output);
        Assert.Empty(await SavedListsAsync());
    }

    [Fact]
    public async Task Clear_Sim_LowVoltage_Refused_Exit5()
    {
        var (exit, output, error) = await ClearAsync("y\n", "--sim-volts", "11.5");

        Assert.Equal(5, exit);
        Assert.Contains("Battery voltage is 11.5 V; at least 12.0 V is needed.", error);
        Assert.DoesNotContain("Continue?", output);
    }

    [Fact]
    public async Task Clear_Sim_ExactlyTwelveVolts_Allowed()
    {
        var (exit, output, error) = await ClearAsync("y\n", "--sim-volts", "12.0");

        Assert.True(exit == 0, error);
        Assert.Contains("Cleared: 2", output);
    }

    [Fact]
    public async Task Clear_Sim_EngineRunning_Refused_Exit5()
    {
        var (exit, _, error) = await ClearAsync("y\n", "--sim-engine-running");

        Assert.Equal(5, exit);
        Assert.Contains("The engine is running.", error);
    }

    [Fact]
    public async Task Clear_DemoPackWithRealHost_Refused_Exit4()
    {
        // Nothing listens on this host/port: if the pack were not checked first, the exit code would be 3.
        var (exit, _, error) = await RunWithInput(
            "y\n", "clear", "--host", "127.0.0.1", "--port", "1", "--pack", ShippedPack("demo"), "--data-dir", _dir);

        Assert.Equal(4, exit);
        Assert.Contains("The demo pack contains made-up data and can't be used with a real car.", error);
    }

    [Fact]
    public async Task Clear_Sim_WritesTheAuditLog_WithoutFaultCodes()
    {
        await ClearAsync("y\n");

        var file = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "cars"), "*.sqlite"));
        await using var store = await CarStore.OpenExistingAsync(file, TimeProvider.System, Ct());
        var entries = await store.ReadAllAsync(Ct());
        Assert.Contains(entries, e => e.Step == LogStep.Result && e.Detail == "Completed.");
        Assert.All(entries, e =>
        {
            Assert.DoesNotContain("12A4B1", e.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("801C20", e.Detail, StringComparison.OrdinalIgnoreCase);
        });
    }
}
