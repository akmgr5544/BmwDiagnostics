using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Features.Problems;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.App.Shell;
using Diag.Knowledge.Model;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Storage;

namespace Diag.App.Features.HealthCheck;

/// <summary>Where the Health check screen is: nothing run yet, scanning, a finished report, or a scan that ended without one.</summary>
public enum HealthCheckState
{
    Ready,
    Running,
    Report,
    Cancelled,
    Failed,
}

/// <summary>
/// The Health check screen. Runs the read-only scan under the operation tracker (so closing the window asks first), shows its
/// progress, and then the report. A stopped or failed scan shows no new report and writes no last-check record; the previous
/// report (if any) is kept in <see cref="LastReport"/> (Problems still opens it) but is hidden while the screen shows the stopped message. Nothing here writes to the car.
/// </summary>
public sealed partial class HealthCheckViewModel : ObservableObject
{
    private readonly AppSession _session;
    private readonly TimeProvider _time;
    private readonly IOperationTracker _tracker;
    private readonly INavigator _navigator;
    private readonly IClipboardService? _clipboard;
    private readonly IFileSaver? _fileSaver;
    private readonly Func<bool> _expertMode;
    private CancellationTokenSource? _cancel;
    private bool _running;

    public HealthCheckViewModel(AppSession session, TimeProvider time, IOperationTracker tracker, INavigator navigator,
        IClipboardService? clipboard = null, Func<bool>? expertMode = null, IFileSaver? fileSaver = null)
    {
        _fileSaver = fileSaver;
        _clipboard = clipboard;
        _expertMode = expertMode ?? (() => false);
        _session = session;
        _time = time;
        _tracker = tracker;
        _navigator = navigator;
        RunCommand = new AsyncRelayCommand(RunAsync, () => State != HealthCheckState.Running);
        ReCheckCommand = RunCommand;
        CancelCommand = new RelayCommand(Cancel, () => State == HealthCheckState.Running);
        OpenProblemCommand = new RelayCommand<ProblemRow>(OpenProblem);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => State == HealthCheckState.Report && LastReport is not null && _fileSaver is not null);
        ClearFaultCodesCommand = new RelayCommand(() => { }, () => false);
        ToggleShowAllCommand = new RelayCommand(() => ShowAllOk = !ShowAllOk);
        ShowReady();
    }

    private void OpenProblem(ProblemRow? row)
    {
        if (row is not { IsFault: true, Fault: not null } || LastReport is null)
        {
            return;
        }

        var detail = new ProblemDetailViewModel(row, row.Module, _session.MaskedVin, _expertMode(), _navigator, _clipboard);
        _navigator.Navigate(detail, selectedKey: "problems");
    }

    /// <summary>Raised as soon as a finished report is on screen, before the last-check record is saved (so Problems can open at once).</summary>
    public event EventHandler? ReportShown;

    /// <summary>Raised after a scan finished, its report is shown and the last-check record is saved. Not raised for a stopped or failed scan.</summary>
    public event EventHandler? ReportCompleted;

    [ObservableProperty]
    public partial HealthCheckState State { get; private set; }

    /// <summary>Addresses looked at so far, and how many there will be (0 until the scan reports its first address).</summary>
    [ObservableProperty]
    public partial int Done { get; private set; }

    [ObservableProperty]
    public partial int Total { get; private set; }

    /// <summary><see cref="Done"/> over <see cref="Total"/>, 0 to 1.</summary>
    public double Progress => Total <= 0 ? 0 : Math.Min(1.0, (double)Done / Total);

    [ObservableProperty]
    public partial string HeaderTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string HeaderSubtitle { get; private set; } = "";

    /// <summary>The addresses the gateway acknowledged that never answered; empty when there were none.</summary>
    [ObservableProperty]
    public partial string SilentText { get; private set; } = "";

    public bool HasSilent => SilentText.Length > 0;

    partial void OnSilentTextChanged(string value) => OnPropertyChanged(nameof(HasSilent));

    [ObservableProperty]
    public partial string TimeText { get; private set; } = "";

    /// <summary>Control units that answered with no faults.</summary>
    [ObservableProperty]
    public partial int UnitsOk { get; private set; }

    /// <summary>Control units that reported at least one fault code.</summary>
    [ObservableProperty]
    public partial int WithProblems { get; private set; }

    /// <summary>Fault codes the knowledge pack marks "stop driving".</summary>
    [ObservableProperty]
    public partial int StopDriving { get; private set; }

    /// <summary>Control units that did not answer or could not be read.</summary>
    [ObservableProperty]
    public partial int NoReply { get; private set; }

    /// <summary>Faults (Stop, Unknown, Soon, Info) then the units that did not answer or could not be read.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ProblemRow> Rows { get; private set; } = [];

    /// <summary>Names of the units that answered with no faults.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> OkUnits { get; private set; } = [];

    [ObservableProperty]
    public partial bool ShowAllOk { get; set; }

    /// <summary>The latest finished report of this session; null until one completes. Problems and the Problem detail read it.</summary>
    public HealthReport? LastReport { get; private set; }

    public IAsyncRelayCommand RunCommand { get; }

    /// <summary>"Try again": runs the whole check again.</summary>
    public IAsyncRelayCommand ReCheckCommand { get; }

    public IRelayCommand CancelCommand { get; }

    public IRelayCommand<ProblemRow> OpenProblemCommand { get; }

    /// <summary>Save report: asks where to save the plain-text report. Off until a report exists.</summary>
    public IAsyncRelayCommand ExportCommand { get; }

    /// <summary>"Saved" after a successful save, a plain message after a failed one, empty otherwise (also when the owner cancelled).</summary>
    [ObservableProperty]
    public partial string SaveStatus { get; private set; } = "";

    public bool HasSaveStatus => SaveStatus.Length > 0;

    partial void OnSaveStatusChanged(string value) => OnPropertyChanged(nameof(HasSaveStatus));

    private async Task ExportAsync()
    {
        var report = LastReport;
        if (report is null || _fileSaver is null)
        {
            return;
        }

        SaveStatus = "";
        try
        {
            var text = HealthReportWording.BuildPlainText(report, _session.MaskedVin, verdictSentence: ReportAssessment.Sentence(report));
            var stamp = TimeZoneInfo.ConvertTime(report.StartedAt, _time.LocalTimeZone).ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
            if (await _fileSaver.SaveTextAsync(Text.Format("Health.Save.FileName", stamp), text))
            {
                SaveStatus = Text.Get("Health.Save.Done");
            }
        }
        catch (Exception)
        {
            SaveStatus = Text.Get("Health.Save.Failed"); // no exception text on screen: it can hold file paths
        }
    }

    /// <summary>Always off: clearing arrives in a later step.</summary>
    public IRelayCommand ClearFaultCodesCommand { get; }

    /// <summary>Opens or closes the list of units with no problems.</summary>
    public IRelayCommand ToggleShowAllCommand { get; }

    public bool IsReady => State == HealthCheckState.Ready;

    public bool IsRunning => State == HealthCheckState.Running;

    public bool IsReport => State == HealthCheckState.Report;

    /// <summary>The scan was stopped or failed: no report, only a message and Run again.</summary>
    public bool IsStopped => State is HealthCheckState.Cancelled or HealthCheckState.Failed;

    /// <summary>"Checking address N of M" while scanning.</summary>
    public string ProgressText => Total <= 0
        ? Text.Get("Health.Running.Starting")
        : Text.Format("Health.Running.Progress", Math.Min(Done + 1, Total), Total);

    /// <summary>"31 control units with no problems".</summary>
    public string OkUnitsText => OkUnits.Count == 1
        ? Text.Get("Health.OkUnits.One")
        : Text.Format("Health.OkUnits.Many", OkUnits.Count);

    /// <summary>"· Checked 2026-12-10 14:32", shown after the eyebrow.</summary>
    public string TimeEyebrow => Text.Format("Health.Eyebrow.Time", TimeText);

    public string ClearFaultCodesNote => Text.Get("Health.Clear.Note");

    partial void OnStateChanged(HealthCheckState value)
    {
        RunCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsReport));
        OnPropertyChanged(nameof(IsStopped));
    }

    partial void OnTimeTextChanged(string value) => OnPropertyChanged(nameof(TimeEyebrow));

    partial void OnOkUnitsChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(OkUnitsText));

    partial void OnDoneChanged(int value)
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
    }

    partial void OnTotalChanged(int value)
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
    }

    private void Cancel()
    {
        try
        {
            _cancel?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The scan ended just now.
        }
    }

    /// <summary>
    /// Runs the check on every address. Ignored while one is already running. A scan that is stopped (Cancel, closing the window,
    /// the session closing) or fails shows no report and writes no last-check record.
    /// </summary>
    public async Task RunAsync()
    {
        if (_running || _session.IsClosed)
        {
            return;
        }

        _running = true;
        var completed = false;
        SaveStatus = "";
        Done = 0;
        Total = 0;
        State = HealthCheckState.Running;
        HeaderTitle = Text.Get("Health.Header.Running");
        HeaderSubtitle = Text.Format("Health.Header.RunningText", 0, 0);
        try
        {
            using var scope = _tracker.Begin(CloseGuard.HealthCheckOperation);
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            _cancel = cancel;
            var token = cancel.Token;
            try
            {
                var service = new HealthCheckService(_session.Client, _session.Pack, _time);
                var report = await service.RunAsync(new HealthCheckOptions(ProbeAllAddresses: true), new Reporter(this), token);

                // A scan that ended because the car went away can look finished (every unit "no reply"): it is not a report.
                if (token.IsCancellationRequested || _session.IsClosed)
                {
                    ShowCancelled();
                    return;
                }

                ShowReport(report);
                completed = true;
                Raise(ReportShown);
                await SaveLastCheckAsync(report);
            }
            catch (OperationCanceledException)
            {
                ShowCancelled();
            }
            catch (Exception) when (_session.IsClosed || token.IsCancellationRequested)
            {
                ShowCancelled(); // the connection was closed under the scan: not a failure to report
            }
            catch (Exception)
            {
                ShowFailed();
            }
            finally
            {
                _cancel = null;
            }
        }
        finally
        {
            _running = false;
            RunCommand.NotifyCanExecuteChanged();
        }

        if (completed)
        {
            Raise(ReportCompleted); // outside the scan's try: a failing subscriber can't turn a shown report into "failed"
        }
    }

    private void Raise(EventHandler? handler)
    {
        try
        {
            handler?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception)
        {
            // A subscriber's problem is not the scan's: the report stays shown.
        }
    }

    private async Task SaveLastCheckAsync(HealthReport report)
    {
        if (_session.IsClosed)
        {
            return;
        }

        try
        {
            var record = new LastCheck(report.StartedAt, report.Present.Count(), ReportAssessment.ProblemCount(report), ReportAssessment.Effective(report));
            await _session.Store.SaveLastCheckAsync(record, CancellationToken.None);
        }
        catch (Exception)
        {
            // The report is still right and shown; only "last check" on the Overview stays as it was.
        }
    }

    private sealed class Reporter(HealthCheckViewModel owner) : IProgress<HealthCheckProgress>
    {
        // Called straight from the scan, which continues on the screen's thread: no extra hop that could arrive late.
        public void Report(HealthCheckProgress value)
        {
            owner.Total = value.Total;
            owner.Done = value.Done;
            owner.HeaderSubtitle = Text.Format("Health.Header.RunningText", value.Done, value.Total);
        }
    }

    private void ShowReady()
    {
        State = HealthCheckState.Ready;
        HeaderTitle = Text.Get("Health.Header.Ready");
        HeaderSubtitle = Text.Get("Health.Header.ReadyText");
    }

    private void ShowCancelled()
    {
        State = HealthCheckState.Cancelled;
        HeaderTitle = Text.Get("Health.Header.Cancelled");
        HeaderSubtitle = Text.Get("Health.Header.CancelledText");
    }

    private void ShowFailed()
    {
        State = HealthCheckState.Failed;
        HeaderTitle = Text.Get("Health.Header.Failed");
        HeaderSubtitle = Text.Get("Health.Header.FailedText");
    }

    /// <summary>Shows a finished report (also how the tests feed reports the simulator can't make).</summary>
    internal void ShowReport(HealthReport report)
    {
        var problems = ReportAssessment.ProblemCount(report);
        var info = ReportAssessment.InfoCount(report);
        HeaderTitle = ReportAssessment.Effective(report) switch
        {
            Verdict.AllClear => Text.Get("Health.Header.None"),
            Verdict.InfoOnly => Text.Get("Health.Header.InfoOnly"),
            Verdict.Incomplete => Text.Get("Health.Header.Incomplete"),
            _ when problems == 1 => Text.Get("Health.Header.Problems.One"),
            _ => Text.Format("Health.Header.Problems.Many", problems),
        };
        var also = info == 0 ? "" : " " + (info == 1 ? Text.Get("Health.Header.AlsoInfo.One") : Text.Format("Health.Header.AlsoInfo.Many", info));
        HeaderSubtitle = $"{HealthReportWording.CheckedLine(report)} {ReportAssessment.Sentence(report)}{also}";
        TimeText = Text.Format("Health.Time", TimeZoneInfo.ConvertTime(report.StartedAt, _time.LocalTimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        SilentText = report.SilentAddresses.Count == 0 ? "" : HealthReportWording.SilentAddressesLine(report.SilentAddresses).Trim();

        // Units with only information messages answered and have no problems: they count as OK so the tiles add up.
        bool InfoOnlyUnit(ModuleResult m) => m.Status == ModuleStatus.HasFaults && m.Faults.All(f => f.Severity == Severity.Info);
        UnitsOk = report.Modules.Count(m => m.Status == ModuleStatus.Ok || InfoOnlyUnit(m));
        WithProblems = report.Modules.Count(m => m.Status == ModuleStatus.HasFaults && !InfoOnlyUnit(m));
        StopDriving = report.Modules.SelectMany(m => m.Faults).Count(f => f.Severity == Severity.Stop);
        NoReply = report.Modules.Count(m => m.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead);
        OkUnits = [.. report.Modules.Where(m => m.Status == ModuleStatus.Ok || InfoOnlyUnit(m)).Select(HealthReportWording.UnitName)];
        ShowAllOk = false;
        Rows = BuildRows(report);
        LastReport = report;
        Done = Total;
        State = HealthCheckState.Report;
    }

    private static IReadOnlyList<ProblemRow> BuildRows(HealthReport report)
    {
        var faultRows = report.Modules
            .SelectMany(module => module.Faults.Select(fault => (Module: module, Fault: fault)))
            .OrderBy(pair => Rank(pair.Fault.Severity))
            .ThenBy(pair => pair.Module.Address)
            .ThenBy(pair => pair.Fault.Dtc.Code)
            .Select(pair => FaultRow(pair.Module, pair.Fault));

        var unitRows = report.Modules
            .Where(m => m.Status is ModuleStatus.NoReply or ModuleStatus.CouldNotRead)
            .OrderBy(m => m.Status) // NoReply before CouldNotRead
            .ThenBy(m => m.Address)
            .Select(UnitRow);

        return [.. faultRows, .. unitRows];
    }

    private static int Rank(Severity severity) => severity switch
    {
        Severity.Stop => 0,
        Severity.Unknown => 1,
        Severity.Soon => 2,
        _ => 3,
    };

    private static ProblemRow FaultRow(ModuleResult module, FoundFault fault)
    {
        var pill = fault.Severity switch
        {
            Severity.Stop => "Health.Pill.Stop",
            Severity.Soon => "Health.Pill.Soon",
            Severity.Info => "Health.Pill.Info",
            _ => "Health.Pill.Unknown", // unknown means unknown, never reassuring
        };
        var state = Text.Get(fault.Dtc.IsActive ? "Health.State.Active" : "Health.State.Stored");
        return new ProblemRow(
            fault.Severity,
            Text.Get(pill),
            HealthReportWording.FaultTitle(fault),
            Text.Format("Health.Row.Subtitle", HealthReportWording.UnitName(module), fault.Dtc.CodeText, state),
            IsFault: true,
            IsNoReply: false,
            module,
            fault);
    }

    private static ProblemRow UnitRow(ModuleResult module)
    {
        var noReply = module.Status == ModuleStatus.NoReply;
        var subtitle = noReply
            ? Text.Get(module.Optional ? "Health.NoReply.Optional" : "Health.NoReply.Required")
            : module.Detail ?? "";
        return new ProblemRow(
            Severity.Unknown,
            Text.Get(noReply ? "Health.Pill.NoReply" : "Health.Pill.CouldNotRead"),
            HealthReportWording.UnitName(module),
            subtitle,
            IsFault: false,
            IsNoReply: true,
            module,
            Fault: null);
    }
}
