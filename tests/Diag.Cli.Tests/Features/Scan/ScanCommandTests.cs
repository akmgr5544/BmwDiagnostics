using static Diag.Cli.Tests.Support.CliRunner;

namespace Diag.Cli.Tests.Features.Scan;

public class ScanCommandTests
{
    [Fact]
    public async Task Scan_Sim_PrintsVerdictCheckSoon_AndBothFaults_ExitCode0()
    {
        var (exit, output, error) = await Run("scan", "--sim");

        Assert.True(exit == 0, error);
        Assert.Contains("Checked 4 control units in ", output);
        Assert.Contains("Verdict: Get it checked soon.", output);
        Assert.Contains("  [soon] Engine computer · 12A4B1 · Exhaust gas sensor reading too low (active)", output);
        Assert.Contains("  [info] Body computer · 801C20 · Voltage dipped during engine start (stored)", output);
        Assert.Contains("  [no reply] Rear-seat entertainment (optional, may not be fitted)", output);
    }

    [Fact]
    public async Task Scan_DemoPackWithRealHost_Refused_ExitCode4()
    {
        // Nothing listens on this host/port: if the pack were not checked first, the exit code would be 3.
        var (exit, _, error) = await Run("scan", "--host", "127.0.0.1", "--port", "1", "--pack", ShippedPack("demo"));

        Assert.Equal(4, exit);
        Assert.Contains("The demo pack contains made-up data and can't be used with a real car.", error);
    }

    [Fact]
    public async Task Scan_BrokenPack_PrintsProblems_ExitCode4()
    {
        var (exit, _, error) = await Run("scan", "--sim", "--pack", BrokenPack());

        Assert.Equal(4, exit);
        Assert.Contains("faults/0x12.yaml: bad code \"12A4B1\"", error);
    }

    [Fact]
    public async Task Scan_ProbeAllWithFgSeriesPack_FindsUnnamedUnits_VerdictUnknown()
    {
        // The real pack names only the gateway and has no fault entries: --probe-all finds the demo car's
        // other units, and their codes are "Not yet described".
        var (exit, output, _) = await Run("scan", "--sim", "--probe-all", "--pack", ShippedPack("fg-series"));

        Assert.Equal(0, exit);
        Assert.Contains("Checked 3 control units in ", output); // 0x10, 0x12, 0x40; silent 0x63 is listed separately
        Assert.Contains("Verdict: Some problems aren't described yet, so we can't say how serious they are. Have them checked.", output);
        Assert.Contains("  [unknown] Control unit 0x12 · 12A4B1 · Not yet described (active)", output);
        Assert.Contains("  [no reply] 1 other address was acknowledged by the gateway but didn't answer (asleep or not fitted): 0x63", output);
    }

    [Fact]
    public async Task Scan_RealPackWithoutProbe_IsNotAllClear_AndSaysHowToCheckEverything()
    {
        // The simulated car has a "soon" fault on 0x12, but fg-series names only the gateway (0x10). Without
        // --probe-all only the gateway is read, so the scan must not say "No problems found".
        var (exit, output, _) = await Run("scan", "--sim", "--pack", ShippedPack("fg-series"));

        Assert.Equal(0, exit);
        Assert.DoesNotContain("No problems found.", output);
        Assert.Contains("Verdict: No problems found in the 1 control unit checked, but the rest of the car wasn't checked. Run 'diag scan --probe-all' to check every unit.", output);
    }
}
