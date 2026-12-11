using CommunityToolkit.Mvvm.ComponentModel;
using Diag.App.Features.HealthCheck;
using Diag.App.Features.Problems;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.App.Tests.Features.Problems;

public class ProblemDetailViewModelTests
{
    internal const string Vin = "WBA12345678901234";
    internal const string Masked = "WBA***********234";

    internal sealed class RecordingNavigator : INavigator
    {
        public int Backs { get; private set; }

        public void Navigate(ObservableObject screen, string? selectedKey = null)
        {
        }

        public void Back() => Backs++;
    }

    internal static ProblemDetailViewModel Create(ModuleResult module, FoundFault fault, bool expert = false,
        INavigator? navigator = null, IClipboardService? clipboard = null)
    {
        var row = RowFor(module, fault);
        return new ProblemDetailViewModel(row, module, Masked, expert, navigator ?? new RecordingNavigator(), clipboard ?? new FakeClipboard());
    }

    private static ProblemRow RowFor(ModuleResult module, FoundFault fault)
    {
        var pill = fault.Severity switch
        {
            Severity.Stop => "Stop driving",
            Severity.Soon => "Check soon",
            Severity.Info => "For information",
            _ => "Not yet described",
        };
        return new ProblemRow(fault.Severity, pill, "", "", true, false, module, fault);
    }

    internal static ModuleResult Unit(FoundFault fault) =>
        new(0x12, new KnownModule(0x12, LocalizedText.En("Engine (DDE)"), false, []), ModuleStatus.HasFaults, [fault], null);

    internal static FoundFault Described(DtcStatus status = DtcStatus.TestFailed) => new(
        new DtcRecord(0x12A4B1, status),
        new FaultInfo(0x12, 0x12A4B1, Severity.Soon, LocalizedText.En("Exhaust gas sensor reading too low"),
            LocalizedText.En("A sensor in the exhaust measures oxygen."), LocalizedText.En("You can keep driving, but book a check."),
            [LocalizedText.En("The sensor is old or dirty"), LocalizedText.En("A small leak")], LocalizedText.En("Clear the code and drive normally."), []));

    internal static FoundFault TitleOnly() => new(
        new DtcRecord(0x801C20, DtcStatus.TestFailed),
        new FaultInfo(0x80, 0x801C20, Severity.Info, LocalizedText.En("Body computer message"), null, null, [], null, []));

    internal static FoundFault Undescribed() => new(new DtcRecord(0xABCDEF, DtcStatus.None), null);

    [Fact]
    public void Detail_ForDescribedFault_FillsAllSections()
    {
        var fault = Described();
        var vm = Create(Unit(fault), fault);

        Assert.Equal("Check soon", vm.PillText);
        Assert.Equal(Severity.Soon, vm.Severity);
        Assert.Equal("Exhaust gas sensor reading too low", vm.Title);
        Assert.Equal("Reported by Engine (DDE) · code 12A4B1", vm.ReportedBy);
        Assert.Equal("You can keep driving, but book a check.", vm.Seriousness);
        Assert.Equal("A sensor in the exhaust measures oxygen.", vm.Meaning);
        Assert.Equal(2, vm.Causes.Count);
        Assert.Equal(1, vm.Causes[0].Number);
        Assert.Equal("A small leak", vm.Causes[1].Text);
        Assert.Equal("Clear the code and drive normally.", vm.Advice);
        Assert.True(vm.IsDescribed);
        Assert.Equal("12A4B1", vm.Code);
        Assert.Equal("Engine (DDE) · 0x12", vm.ControlUnit);
        Assert.Equal("Active now", vm.Status);
        Assert.Equal("Not available yet", vm.TimesSeen);
        Assert.Equal("Not available yet", vm.FirstSeen);
        Assert.Equal("Not available yet", vm.LastSeen);
        Assert.False(vm.ClearThisCodeCommand.CanExecute(null));
        Assert.Equal("Arrives with the clear flow", vm.ClearThisCodeNote);
    }

    [Fact]
    public void Detail_WithOnlyATitle_HidesTheEmptySections()
    {
        var fault = TitleOnly();
        var vm = Create(Unit(fault), fault);

        Assert.Equal("Body computer message", vm.Title);
        Assert.Null(vm.Seriousness);
        Assert.Null(vm.Meaning);
        Assert.Empty(vm.Causes);
        Assert.Null(vm.Advice);
        Assert.False(vm.HasSeriousness);
        Assert.False(vm.HasMeaning);
        Assert.False(vm.HasCauses);
        Assert.False(vm.HasAdvice);
        Assert.False(vm.HasDescription);
        Assert.True(vm.IsDescribed);
    }

    [Fact]
    public void Detail_UndescribedCode_SaysNotYetDescribed()
    {
        var fault = Undescribed();
        var vm = Create(Unit(fault), fault);

        Assert.Equal("Not yet described", vm.Title);
        Assert.Equal("Not yet described", vm.PillText);
        Assert.Equal(Severity.Unknown, vm.Severity);
        Assert.False(vm.IsDescribed);
        Assert.False(vm.HasSeriousness);
        Assert.False(vm.HasMeaning);
        Assert.False(vm.HasCauses);
        Assert.False(vm.HasAdvice);
        Assert.Contains("isn't in our list yet", vm.UndescribedText);
        Assert.Equal("Stored", vm.Status);
        Assert.DoesNotContain("all clear", vm.UndescribedText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Detail_RawStatus_OnlyInExpertMode()
    {
        var fault = Described((DtcStatus)0x09);
        var normal = Create(Unit(fault), fault, expert: false);
        var expert = Create(Unit(fault), fault, expert: true);

        Assert.False(normal.ShowRawStatus);
        Assert.True(expert.ShowRawStatus);
        Assert.Equal("0x09", expert.RawStatus);
        Assert.DoesNotContain("Raw status", normal.BuildCopyText());
        Assert.Contains("Raw status: 0x09", expert.BuildCopyText());
    }

    [Fact]
    public async Task Detail_NeverContainsTheFullVin()
    {
        var fault = Described();
        var clipboard = new FakeClipboard();
        var vm = Create(Unit(fault), fault, expert: true, clipboard: clipboard);

        await vm.CopyForMechanicCommand.ExecuteAsync(null);

        var all = string.Join("\n", vm.Title, vm.ReportedBy, vm.ControlUnit, vm.Meaning, vm.Advice, clipboard.Text);
        Assert.DoesNotContain(Vin, all);
        Assert.Contains(Masked, clipboard.Text);
        Assert.Contains("12A4B1", clipboard.Text);
        Assert.Contains("Engine (DDE) · 0x12", clipboard.Text);
        Assert.Contains("Active now", clipboard.Text);
        Assert.Contains("Exhaust gas sensor reading too low", clipboard.Text);
        Assert.Contains("A sensor in the exhaust measures oxygen.", clipboard.Text);
    }

    [Fact]
    public async Task Copy_ForUndescribedCode_HasNoInventedMeaning()
    {
        var fault = Undescribed();
        var clipboard = new FakeClipboard();
        var vm = Create(Unit(fault), fault, clipboard: clipboard);

        await vm.CopyForMechanicCommand.ExecuteAsync(null);

        Assert.Contains("Not yet described", clipboard.Text);
        Assert.Contains("ABCDEF", clipboard.Text);
        Assert.DoesNotContain("What it means", clipboard.Text);
    }

    [Fact]
    public void Back_ReturnsToTheReport()
    {
        var navigator = new RecordingNavigator();
        var fault = Described();
        var vm = Create(Unit(fault), fault, navigator: navigator);

        vm.BackCommand.Execute(null);

        Assert.Equal(1, navigator.Backs);
    }
}
