using static Diag.Cli.Tests.Support.CliRunner;
using Diag.Services.SessionLog;
using Diag.Services.Storage;

namespace Diag.Cli.Tests.Features.CbsReset;

public sealed class CbsResetCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-cli-cbs-tests", Guid.NewGuid().ToString("N"));

    // "y" confirms the summary; each empty line is the owner pressing Enter after a step (there are four steps).
    private const string AllStepsDone = "y\n\n\n\n\n";

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private Task<(int Exit, string Out, string Err)> CbsAsync(string input, params string[] extra) =>
        RunWithInput(input, ["cbs-reset", "--sim", "--data-dir", _dir, .. extra]);

    [Fact]
    public async Task CbsReset_Sim_AllStepsDone_Confirmed_Exit0()
    {
        var (exit, output, error) = await CbsAsync(AllStepsDone);

        Assert.True(exit == 0, error);
        Assert.Contains("Test item A: 1500 km, 60 days left", output);
        Assert.Contains("Step 1: Switch the ignition on with the engine off.", output);
        Assert.Contains("Step 4: Come back here and say you're done.", output);
        Assert.Contains(
            "Service reminder reset confirmed: Test item A went from 1500 km / 60 days to 30000 km / 730 days.", output);
    }

    [Fact]
    public async Task CbsReset_Sim_ResetFails_NotChanged()
    {
        var (exit, output, _) = await CbsAsync(AllStepsDone, "--sim-reset-fails");

        Assert.Equal(0, exit);
        Assert.Contains("The values did not change, so the reset is not confirmed. Try the steps again.", output);
        Assert.DoesNotContain("reset confirmed", output);
    }

    [Fact]
    public async Task CbsReset_OwnerTypesQ_Cancelled()
    {
        var (exit, output, _) = await CbsAsync("y\n\nq\n");

        Assert.Equal(0, exit);
        Assert.Contains("Step 2:", output);
        Assert.DoesNotContain("Step 3:", output);
        // The app itself changes nothing, but the owner may already have done the reset on the cluster.
        Assert.Contains(
            "Stopped before the end. The app made no change itself; if you already did the reset on the cluster, it may have taken effect.",
            output);
        Assert.DoesNotContain("Nothing was changed on the car", output);
    }

    [Fact]
    public async Task CbsReset_InputEnds_AtTheQuestion_CountsAsNo_Exit5()
    {
        var (exit, output, _) = await CbsAsync("");

        Assert.Equal(5, exit);
        Assert.Contains("Nothing was changed.", output);
        Assert.DoesNotContain("Step 1:", output);
    }

    [Fact]
    public async Task CbsReset_Sim_12Point1Volts_Refused_ButClearIsAllowedAtTheSameVoltage()
    {
        var (exit, output, error) = await CbsAsync(AllStepsDone, "--sim-volts", "12.1");

        Assert.Equal(5, exit);
        Assert.Contains("Battery voltage is 12.1 V; at least 12.2 V is needed.", error);
        Assert.DoesNotContain("Step 1:", output);

        var clear = await RunWithInput("y\n", "clear", "--sim", "--data-dir", _dir, "--sim-volts", "12.1");
        Assert.True(clear.Exit == 0, clear.Err);
    }

    [Fact]
    public async Task CbsReset_ReadingUnavailable_StepsOnly()
    {
        var (exit, output, _) = await CbsAsync(AllStepsDone, "--sim-cbs-unavailable");

        Assert.Equal(0, exit);
        Assert.Contains("The service values can't be read for this car yet", output);
        Assert.Contains("Step 4:", output);
        Assert.Contains(
            "CBS reading is not available for this car yet, so I can't confirm the reset. The steps above are all you need to do on the car.",
            output);
    }

    [Fact]
    public async Task CbsReset_Sim_WritesTheAuditLog()
    {
        await CbsAsync(AllStepsDone);

        var file = Assert.Single(Directory.GetFiles(Path.Combine(_dir, "cars"), "*.sqlite"));
        await using var store = await CarStore.OpenExistingAsync(file, TimeProvider.System, new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);
        var entries = await store.ReadAllAsync(CancellationToken.None);
        Assert.All(entries, e => Assert.Equal("cbs-reset", e.ActionId));
        Assert.Contains(entries, e => e.Step == LogStep.Verification && e.Detail == "Result: ResetConfirmed.");
        Assert.Contains(entries, e => e.Step == LogStep.Result && e.Detail == "Completed.");
    }
}
