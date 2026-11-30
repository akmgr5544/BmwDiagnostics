using Diag.Cli.Tests.Support;
using static Diag.Cli.Tests.Support.CliRunner;

namespace Diag.Cli.Tests.Features.Discover;

public class DiscoverCommandTests
{
    private const string NoCarMessage = "No car found: is the ignition on? Is the cable in the OBD port under the dashboard?";

    [Fact]
    public async Task Discover_Sim_PrintsFoundLine()
    {
        var (exit, output, _) = await Run("discover", "--sim");

        Assert.Equal(0, exit);
        Assert.Contains("Found car VIN WBA00000000000001 at 127.0.0.1 (gateway 0x10)", output);
    }

    [Fact]
    public async Task Discover_NothingFound_PrintsNoCarMessage_ExitCode2()
    {
        var (exit, _, error) = await Run("discover", "--timeout", "0.3", "--targets", $"127.0.0.1:{FreePorts.Udp()}");

        Assert.Equal(2, exit);
        Assert.Contains(NoCarMessage, error);
    }
}
