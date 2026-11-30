using Diag.Cli.Tests.Support;
using static Diag.Cli.Tests.Support.CliRunner;

namespace Diag.Cli.Tests.Features.Vin;

public class VinCommandTests
{
    [Fact]
    public async Task Vin_Sim_PrintsFakeVin_ExitCode0()
    {
        var (exit, output, _) = await Run("vin", "--sim");

        Assert.Equal(0, exit);
        Assert.Contains("VIN: WBA00000000000001", output);
    }

    [Fact]
    public async Task Vin_ClosedPort_PrintsConnectMessage_ExitCode3()
    {
        var (exit, _, error) = await Run("vin", "--host", "127.0.0.1", "--port", FreePorts.Tcp().ToString());

        Assert.Equal(3, exit);
        Assert.Contains("Could not connect to the car's gateway", error);
    }
}
