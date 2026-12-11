using CommunityToolkit.Mvvm.ComponentModel;
using Diag.App.Features.HealthCheck;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.App.Tests.Support;
using Diag.Knowledge.Model;
using Diag.Protocols.Uds;

namespace Diag.App.Tests.Features.HealthCheck;

public sealed class ReportExportTests : IAsyncDisposable
{
    private readonly SessionFixture _fixture = new();
    private readonly OperationTracker _tracker = new();

    public ValueTask DisposeAsync() => _fixture.DisposeAsync();

    private sealed class FakeNavigator : INavigator
    {
        public List<ObservableObject> Navigated { get; } = [];

        public void Navigate(ObservableObject screen, string? selectedKey = null) => Navigated.Add(screen);

        public void Back()
        {
        }
    }

    private HealthCheckViewModel Create(AppSession session, FakeNavigator? navigator = null, IFileSaver? saver = null, IClipboardService? clipboard = null) =>
        new(session, TimeProvider.System, _tracker, navigator ?? new FakeNavigator(), clipboard, null, saver);

    private async Task<(HealthCheckViewModel Vm, FakeFileSaver Saver, AppSession Session)> ReportAsync(FakeFileSaver? saver = null)
    {
        saver ??= new FakeFileSaver();
        var session = await _fixture.OpenDemoAsync();
        var vm = Create(session, saver: saver);
        await vm.RunAsync();
        Assert.Equal(HealthCheckState.Report, vm.State);
        return (vm, saver, session);
    }

    [Fact]
    public async Task Export_SavesThePlainTextWithMaskedVinAndANameWithoutVin()
    {
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [new DtcRecord(0x12A4B1, DtcStatus.TestFailed)] };
        var session = await _fixture.OpenRealAsync(dtcs);
        var saver = new FakeFileSaver();
        var vm = Create(session, saver: saver);
        await vm.RunAsync();
        Assert.Equal(HealthCheckState.Report, vm.State);

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(1, saver.Calls);
        Assert.Contains(session.MaskedVin, saver.Text);
        Assert.Contains("12A4B1", saver.Text);
        Assert.DoesNotContain(SessionFixture.CarVin, saver.Text);
        Assert.DoesNotContain(SessionFixture.CarVin, saver.Name);
        Assert.StartsWith("DriveCheck report ", saver.Name);
        Assert.EndsWith(".txt", saver.Name);
        Assert.Matches(@"^DriveCheck report \d{4}-\d{2}-\d{2} \d{4}\.txt$", saver.Name);
        Assert.Equal(Text.Get("Health.Save.Done"), vm.SaveStatus);
        Assert.True(vm.HasSaveStatus);
    }

    [Fact]
    public async Task Export_WhenThePickerIsCancelled_ShowsNothingAndDoesNotThrow()
    {
        var (vm, saver, _) = await ReportAsync(new FakeFileSaver { Result = false });

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(1, saver.Calls);
        Assert.Equal("", vm.SaveStatus);
        Assert.False(vm.HasSaveStatus);
    }

    [Fact]
    public async Task Export_WhenTheFileWriteFails_ShowsAPlainMessage()
    {
        var (vm, _, _) = await ReportAsync(new FakeFileSaver { Throws = new IOException("disk /secret/path full") });

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(Text.Get("Health.Save.Failed"), vm.SaveStatus);
        Assert.DoesNotContain("secret", vm.SaveStatus);
        Assert.DoesNotContain("IOException", vm.SaveStatus);
    }

    [Fact]
    public async Task Export_Saved_IsClearedWhenANewRunStarts()
    {
        var (vm, _, _) = await ReportAsync();
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.True(vm.HasSaveStatus);

        await vm.RunAsync();

        Assert.False(vm.HasSaveStatus);
        Assert.Equal("", vm.SaveStatus);
    }

    [Fact]
    public async Task Export_IsDisabledWhileNoReportExists()
    {
        var session = await _fixture.OpenDemoAsync();
        var vm = Create(session, saver: new FakeFileSaver());

        Assert.False(vm.ExportCommand.CanExecute(null));

        await vm.RunAsync();
        Assert.True(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Export_WithNoFileSaverRegistered_IsDisabled()
    {
        var session = await _fixture.OpenDemoAsync();
        var vm = Create(session);
        await vm.RunAsync();

        Assert.False(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task CopyForMechanic_CopiesTheCodeUnitStatusAndMaskedVin_AndConfirms()
    {
        var dtcs = new Dictionary<byte, IReadOnlyList<DtcRecord>> { [0x12] = [new DtcRecord(0x12A4B1, DtcStatus.TestFailed)] };
        var session = await _fixture.OpenRealAsync(dtcs);
        var navigator = new FakeNavigator();
        var clipboard = new FakeClipboard();
        var vm = Create(session, navigator, clipboard: clipboard);
        await vm.RunAsync();
        vm.OpenProblemCommand.Execute(vm.Rows.First(r => r.IsFault));
        var detail = Assert.IsType<Diag.App.Features.Problems.ProblemDetailViewModel>(Assert.Single(navigator.Navigated));

        await detail.CopyForMechanicCommand.ExecuteAsync(null);

        Assert.Contains("12A4B1", clipboard.Text);
        Assert.Contains(session.MaskedVin, clipboard.Text);
        Assert.Contains(detail.ControlUnit, clipboard.Text);
        Assert.Contains(detail.Status, clipboard.Text);
        Assert.DoesNotContain(SessionFixture.CarVin, clipboard.Text);
        Assert.Equal(Text.Get("Problem.Copy.Done"), detail.CopyStatus);
        Assert.True(detail.HasCopyStatus);
    }

    [Fact]
    public async Task CopyForMechanic_WithNoClipboardRegistered_DoesNotThrow_AndDoesNotClaimItCopied()
    {
        var session = await _fixture.OpenDemoAsync();
        var navigator = new FakeNavigator();
        var vm = Create(session, navigator);
        await vm.RunAsync();
        vm.OpenProblemCommand.Execute(vm.Rows.First(r => r.IsFault));
        var detail = Assert.IsType<Diag.App.Features.Problems.ProblemDetailViewModel>(Assert.Single(navigator.Navigated));

        await detail.CopyForMechanicCommand.ExecuteAsync(null);

        Assert.NotEqual(Text.Get("Problem.Copy.Done"), detail.CopyStatus);
    }
}
