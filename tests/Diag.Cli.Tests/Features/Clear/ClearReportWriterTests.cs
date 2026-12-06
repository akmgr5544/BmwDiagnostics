using Diag.Cli.Features.Clear;
using Diag.Cli.Shared;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.ClearFaults;
using Diag.Services.HealthCheck.Model;

namespace Diag.Cli.Tests.Features.Clear;

public class ClearReportWriterTests
{
    private static KnowledgePack Pack() => new(
        "t", "0.1.0", LocalizedText.En("t"), isDemo: false,
        [new KnownModule(0x12, LocalizedText.En("Engine computer"), Optional: false, ["test fixture"])],
        []);

    private static async Task<string> WriteAsync(ClearReport report)
    {
        var output = new StringWriter();
        await new ClearReportWriter(new CliConsole(output, TextWriter.Null, TextReader.Null)).WriteAsync(report, Pack());
        return output.ToString();
    }

    [Fact]
    public async Task UnitNotConfirmedCleared_ListsItsEarlierFaults_SoTheOwnerCanSeeWhichCodesAreInDoubt()
    {
        var fault = new FoundFault(new DtcRecord(0x12A4B1, DtcStatus.Confirmed), Info: null);
        var report = new ClearReport(
            [],
            [],
            [new UnitProblem(0x12, ClearClassifier.NotReReadReason, [fault])],
            NothingToClear: false);

        var output = await WriteAsync(report);

        Assert.Contains("Did not respond: 1", output);
        Assert.Contains($"  [no answer] Engine computer: {ClearClassifier.NotReReadReason}", output);
        Assert.Contains("    [not confirmed cleared] Not yet described · 12A4B1", output);
    }

    [Fact]
    public async Task UnitThatCouldNotBeReadBefore_HasNoEarlierFaultsToList()
    {
        var report = new ClearReport([], [], [new UnitProblem(0x12, "Did not answer.", [])], NothingToClear: false);

        var output = await WriteAsync(report);

        Assert.DoesNotContain("not confirmed cleared]", output);
    }
}
