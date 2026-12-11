using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;
using static Diag.Services.Tests.Support.TestPack;

namespace Diag.Services.Tests.HealthCheck;

public class HealthReportWordingTests
{
    private const string Hint = "Run 'diag scan --probe-all' to check every unit.";

    private static ModuleResult Unit(byte address, ModuleStatus status, bool optional = false, string? detail = null, params FoundFault[] faults) =>
        new(address, Module(address, $"Unit {address:X2}", optional), status, faults, detail);

    private static HealthReport Report(bool everyAddress, params ModuleResult[] modules) =>
        new(DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(1.25), modules, everyAddress);

    [Fact]
    public void VerdictSentence_AllSixVerdicts_UseTheCliWording()
    {
        var ok = Unit(0x10, ModuleStatus.Ok);

        Assert.Equal("No problems found.",
            HealthReportWording.VerdictSentence(Report(true, ok)));
        Assert.Equal("Only information messages. Nothing needs fixing.",
            HealthReportWording.VerdictSentence(Report(true, Unit(0x40, ModuleStatus.HasFaults, faults: Found(Severity.Info)))));
        Assert.Equal(
            "No problems found in the 2 control units checked, but the rest of the car wasn't checked.",
            HealthReportWording.VerdictSentence(Report(false, ok, Unit(0x12, ModuleStatus.Ok))));
        Assert.Equal(
            "No problems found in the 1 control unit checked, but the rest of the car wasn't checked.",
            HealthReportWording.VerdictSentence(Report(false, ok)));
        Assert.Equal("No problems found, but some control units didn't answer.",
            HealthReportWording.VerdictSentence(Report(true, ok, Unit(0x12, ModuleStatus.NoReply))));
        Assert.Equal("Get it checked soon.",
            HealthReportWording.VerdictSentence(Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: Found(Severity.Soon)))));
        Assert.Equal("Some problems aren't described yet, so we can't say how serious they are. Have them checked.",
            HealthReportWording.VerdictSentence(Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: Found(null)))));
        Assert.Equal("Stop driving and get help.",
            HealthReportWording.VerdictSentence(Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: Found(Severity.Stop)))));
    }

    [Fact]
    public void VerdictSentence_IncompleteWithHint_AppendsTheHint()
    {
        var report = Report(false, Unit(0x10, ModuleStatus.Ok), Unit(0x12, ModuleStatus.Ok));

        Assert.Equal(
            "No problems found in the 2 control units checked, but the rest of the car wasn't checked. " + Hint,
            HealthReportWording.VerdictSentence(report, Hint));
    }

    [Fact]
    public void FaultTitle_UndescribedCode_SaysNotYetDescribed() =>
        Assert.Equal("Not yet described", HealthReportWording.FaultTitle(Found(null)));

    [Fact]
    public void FaultTitle_DescribedCode_UsesThePackTitle() =>
        Assert.Equal("Test fault", HealthReportWording.FaultTitle(Found(Severity.Soon)));

    [Fact]
    public void UnitName_UnnamedUnit_UsesHexAddress() =>
        Assert.Equal("Control unit 0x0A",
            HealthReportWording.UnitName(new ModuleResult(0x0A, null, ModuleStatus.NoReply, [], null)));

    [Fact]
    public void UnitName_NamedUnit_UsesThePackName() =>
        Assert.Equal("Unit 12", HealthReportWording.UnitName(Unit(0x12, ModuleStatus.Ok)));

    [Fact]
    public void StateWord_ActiveAndStored()
    {
        Assert.Equal("active", HealthReportWording.StateWord(new DtcRecord(1, DtcStatus.TestFailed)));
        Assert.Equal("stored", HealthReportWording.StateWord(new DtcRecord(1, DtcStatus.Confirmed)));
    }

    [Fact]
    public void SeverityLabel_IsLowerCase() =>
        Assert.Equal("soon", HealthReportWording.SeverityLabel(Severity.Soon));

    [Fact]
    public void SilentAddressesLine_OneAndMany()
    {
        Assert.Equal(
            "  [no reply] 1 other address was acknowledged by the gateway but didn't answer (asleep or not fitted): 0x63",
            HealthReportWording.SilentAddressesLine([0x63]));
        Assert.Equal(
            "  [no reply] 2 other addresses were acknowledged by the gateway but didn't answer (asleep or not fitted): 0x63, 0x0A",
            HealthReportWording.SilentAddressesLine([0x63, 0x0A]));
    }

    [Fact]
    public void BuildPlainText_NeverContainsTheFullVin()
    {
        const string fullVin = "WBA00000000000001";
        var report = Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: Found(Severity.Soon)));

        var text = HealthReportWording.BuildPlainText(report, "WBA***********001");

        Assert.DoesNotContain(fullVin, text);
        Assert.Contains("WBA***********001", text);
        Assert.Contains("12A4B1", text);
        Assert.Contains("Get it checked soon.", text);
    }

    [Fact]
    public void BuildPlainText_ListsNoReplyAndCouldNotReadUnits()
    {
        var report = new HealthReport(
            DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(2), [
                Unit(0x10, ModuleStatus.Ok),
                Unit(0x63, ModuleStatus.NoReply, optional: true),
                Unit(0x12, ModuleStatus.CouldNotRead, detail: "refused"),
            ], CheckedEveryAddress: true) { SilentAddresses = [0x0A] };

        var text = HealthReportWording.BuildPlainText(report, "WBA***********001");

        Assert.Contains("[no reply] Unit 63 (optional, may not be fitted)", text);
        Assert.Contains("[couldn't read] Unit 12: refused", text);
        Assert.Contains("1 other address was acknowledged by the gateway but didn't answer", text);
        Assert.Contains("0x0A", text);
    }

    [Fact]
    public void BuildPlainText_DescribedFault_ListsMeaningSeriousnessAndAdvice()
    {
        var info = new FaultInfo(0x12, 0x12A4B1, Severity.Soon, LocalizedText.En("Sensor too low"),
            LocalizedText.En("A sensor measures oxygen."), LocalizedText.En("Keep driving, book a check."), [], LocalizedText.En("See a mechanic."), []);
        var fault = new FoundFault(new DtcRecord(0x12A4B1, DtcStatus.TestFailed), info);

        var text = HealthReportWording.BuildPlainText(Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: fault)), "WBA***********001");

        Assert.Contains("[soon] Unit 12 · 12A4B1 · Sensor too low (active)", text);
        Assert.Contains("    What it means: A sensor measures oxygen.", text);
        Assert.Contains("    How serious: Keep driving, book a check.", text);
        Assert.Contains("    What to do: See a mechanic.", text);
    }

    [Fact]
    public void BuildPlainText_TitleOnlyFault_HasNoDetailLines()
    {
        var info = new FaultInfo(0x12, 0x12A4B1, Severity.Info, LocalizedText.En("Body message"), null, null, [], null, []);
        var fault = new FoundFault(new DtcRecord(0x12A4B1, DtcStatus.Confirmed), info);

        var text = HealthReportWording.BuildPlainText(Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: fault)), "WBA***********001");

        Assert.Contains("Body message", text);
        Assert.DoesNotContain("What it means", text);
        Assert.DoesNotContain("How serious", text);
        Assert.DoesNotContain("What to do", text);
    }

    [Fact]
    public void BuildPlainText_UndescribedFault_SaysNotYetDescribedAndInventsNothing()
    {
        var text = HealthReportWording.BuildPlainText(
            Report(true, Unit(0x12, ModuleStatus.HasFaults, faults: Found(null))), "WBA***********001");

        Assert.Contains("[unknown] Unit 12 · 12A4B1 · Not yet described", text);
        Assert.DoesNotContain("What it means", text);
        Assert.DoesNotContain("How serious", text);
        Assert.DoesNotContain("What to do", text);
    }
}
