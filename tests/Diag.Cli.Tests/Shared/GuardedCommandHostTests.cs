using Diag.Cli.Shared;
using Diag.Services.Actions;

namespace Diag.Cli.Tests.Shared;

public class GuardedCommandHostTests
{
    [Fact]
    public async Task ReportAsync_FailedAfterChange_PrintsTheMessagesAndTheHint_ExitCode3()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var host = new GuardedCommandHost(new CliConsole(output, error, TextReader.Null), null!, null!, null!);
        var result = new RunResult<string>(
            RunStatus.FailedAfterChange,
            null,
            ["This stopped after the car was changed: The gateway closed the connection.", "A clear was sent, or may have been sent, to: 0x12. Those units may have been cleared."]);

        var exit = await host.ReportAsync(result, _ => Task.CompletedTask, afterChangeHint: "See 'diag snapshots list'.");

        Assert.Equal(3, exit);
        Assert.Contains("This stopped after the car was changed", error.ToString());
        Assert.Contains("0x12", error.ToString());
        Assert.Contains("See 'diag snapshots list'.", error.ToString());
        Assert.Equal("", output.ToString());
    }
}
