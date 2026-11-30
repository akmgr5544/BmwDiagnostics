using Diag.Knowledge.Model;
using Diag.Services.HealthCheck.Model;
using static Diag.Services.Tests.Support.TestPack;

namespace Diag.Services.Tests.HealthCheck.Model;

public class VerdictTests
{
    private static ModuleResult Unit(byte address, ModuleStatus status, bool optional = false, params FoundFault[] faults) =>
        new(address, Module(address, $"Unit {address:X2}", optional), status, faults, null);

    /// <summary>A report where every address was checked (--probe-all).</summary>
    private static HealthReport Report(params ModuleResult[] modules) =>
        new(DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(1), modules, CheckedEveryAddress: true);

    /// <summary>A report where only the pack's units were read.</summary>
    private static HealthReport PackOnlyReport(params ModuleResult[] modules) =>
        new(DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(1), modules, CheckedEveryAddress: false);

    [Fact]
    public void NoFaults_AllRequiredAnswered_IsAllClear()
    {
        var report = Report(Unit(0x10, ModuleStatus.Ok), Unit(0x12, ModuleStatus.Ok));

        Assert.True(report.IsComplete);
        Assert.Equal(Verdict.AllClear, report.Verdict);
    }

    [Fact]
    public void OnlyInfo_IsInfoOnly()
    {
        var report = Report(Unit(0x10, ModuleStatus.Ok), Unit(0x40, ModuleStatus.HasFaults, false, Found(Severity.Info)));

        Assert.Equal(Verdict.InfoOnly, report.Verdict);
    }

    [Fact]
    public void Info_AndRequiredNoReply_IsIncomplete()
    {
        var report = Report(Unit(0x40, ModuleStatus.HasFaults, false, Found(Severity.Info)), Unit(0x12, ModuleStatus.NoReply));

        Assert.False(report.IsComplete);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public void RequiredCouldNotRead_IsIncomplete()
    {
        var report = Report(Unit(0x10, ModuleStatus.Ok), Unit(0x12, ModuleStatus.CouldNotRead));

        Assert.False(report.IsComplete);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public void OptionalNoReply_StaysAllClear()
    {
        var report = Report(Unit(0x10, ModuleStatus.Ok), Unit(0x63, ModuleStatus.NoReply, optional: true));

        Assert.True(report.IsComplete);
        Assert.Equal(Verdict.AllClear, report.Verdict);
    }

    [Fact]
    public void NotPresent_IsLeftOutOfPresent_AndDoesNotCountAgainstCompleteness()
    {
        var report = Report(Unit(0x10, ModuleStatus.Ok), Unit(0x20, ModuleStatus.NotPresent));

        Assert.Equal(new byte[] { 0x10 }, report.Present.Select(m => m.Address));
        Assert.True(report.IsComplete);
    }

    [Fact]
    public void Soon_IsCheckSoon()
    {
        var report = Report(Unit(0x12, ModuleStatus.HasFaults, false, Found(Severity.Soon)));

        Assert.Equal(Verdict.CheckSoon, report.Verdict);
    }

    [Fact]
    public void SoonAndUndescribed_IsUnknown()
    {
        var report = Report(Unit(0x12, ModuleStatus.HasFaults, false, Found(Severity.Soon), Found(severity: null)));

        Assert.Equal(Verdict.Unknown, report.Verdict);
    }

    [Fact]
    public void StopAndUnknown_IsStopDriving()
    {
        var report = Report(Unit(0x12, ModuleStatus.HasFaults, false, Found(Severity.Stop), Found(Severity.Unknown)));

        Assert.Equal(Verdict.StopDriving, report.Verdict);
    }

    [Fact]
    public void FoundFault_WithoutInfo_IsUndescribed_SeverityUnknown()
    {
        var fault = Found(severity: null);

        Assert.False(fault.IsDescribed);
        Assert.Equal(Severity.Unknown, fault.Severity);
    }

    [Fact]
    public void NoFaults_ButOnlyPackUnitsChecked_IsIncomplete_NeverAllClear()
    {
        // The shipped real pack names only the gateway: "No problems found" after one unit would be a false all-clear.
        var report = PackOnlyReport(Unit(0x10, ModuleStatus.Ok));

        Assert.True(report.IsComplete);
        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public void OnlyInfo_ButOnlyPackUnitsChecked_IsIncomplete()
    {
        var report = PackOnlyReport(Unit(0x40, ModuleStatus.HasFaults, false, Found(Severity.Info)));

        Assert.Equal(Verdict.Incomplete, report.Verdict);
    }

    [Fact]
    public void Soon_WhenOnlyPackUnitsChecked_IsStillCheckSoon()
    {
        var report = PackOnlyReport(Unit(0x12, ModuleStatus.HasFaults, false, Found(Severity.Soon)));

        Assert.Equal(Verdict.CheckSoon, report.Verdict);
    }
}
