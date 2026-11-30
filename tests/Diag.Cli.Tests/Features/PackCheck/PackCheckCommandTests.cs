using static Diag.Cli.Tests.Support.CliRunner;

namespace Diag.Cli.Tests.Features.PackCheck;

public class PackCheckCommandTests
{
    [Fact]
    public async Task PackCheck_FgSeries_PrintsOk_ExitCode0()
    {
        var (exit, output, _) = await Run("pack-check", ShippedPack("fg-series"));

        Assert.Equal(0, exit);
        Assert.Contains("Pack fg-series 0.1.0: 1 modules, 0 fault entries. OK.", output);
    }

    [Fact]
    public async Task PackCheck_Demo_PrintsOk_ExitCode0()
    {
        var (exit, output, _) = await Run("pack-check", ShippedPack("demo"));

        Assert.Equal(0, exit);
        Assert.Contains("Pack demo 0.1.0: 4 modules, 2 fault entries. OK.", output);
    }

    [Fact]
    public async Task PackCheck_BrokenPack_ListsProblems_ExitCode4()
    {
        var (exit, output, error) = await Run("pack-check", BrokenPack());

        Assert.Equal(4, exit);
        Assert.Contains("faults/0x12.yaml: bad code \"12A4B1\"", error);
        Assert.DoesNotContain("OK.", output);
    }
}
