using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Features.Settings;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.Services.HealthCheck.Model;
using Diag.Services.Storage;

namespace Diag.App.Features.Overview;

/// <summary>A quick action button and the reason it is off (all are off until later steps of the build).</summary>
public sealed record QuickAction(string Title, bool IsEnabled, string Note);

/// <summary>
/// The Overview screen. Everything shown is real, or marked "not available for this car yet", or (for the demo car only)
/// labelled "demo value": a number nobody read is never shown as if it were real. The VIN appears masked.
/// </summary>
public sealed partial class OverviewViewModel(AppSession session, TimeProvider time, DistanceUnit units) : ObservableObject
{
    private const double KilometresPerMile = 1.609344;

    public bool IsDemo => session.IsDemo;

    public string HeaderTitle => Text.Get(session.IsDemo ? "Overview.DemoCar" : "Overview.YourCar");

    /// <summary><c>VIN WBA…0001 · gateway 169.254.12.7</c> for a car; a short note for the demo car.</summary>
    public string HeaderText => session.IsDemo
        ? Text.Get("Overview.DemoNote")
        : Text.Format("Connect.FoundCar", session.MaskedVin, session.GatewayText);

    [ObservableProperty]
    public partial string LastCheckText { get; private set; } = Text.Get("Overview.LastCheck.None");

    [ObservableProperty]
    public partial string ProblemsCardText { get; private set; } = Text.Get("Overview.LastCheck.None");

    /// <summary>Second line of the Problems card; empty when there is no readable last check.</summary>
    [ObservableProperty]
    public partial string ProblemsDetailText { get; private set; } = "";

    [ObservableProperty]
    public partial string NextServiceText { get; private set; } = Text.Get("Overview.NotAvailable");

    [ObservableProperty]
    public partial string BatteryText { get; private set; } = Text.Get("Overview.NotAvailable");

    private Func<Task>? _runHealthCheck;
    private IAsyncRelayCommand? _runHealthCheckCommand;

    public string RunHealthCheckTitle => Text.Get("Overview.RunCheck");

    /// <summary>The big Run button: goes to the Health check screen and starts the scan. Off until the shell attaches the screen (see <see cref="AttachRunHealthCheck"/>).</summary>
    public IAsyncRelayCommand RunHealthCheckCommand => _runHealthCheckCommand ??= new AsyncRelayCommand(RunAsync, () => _runHealthCheck is not null);

    /// <summary>The shell gives the Run button its action once the Health check screen for this session exists.</summary>
    public void AttachRunHealthCheck(Func<Task> run)
    {
        _runHealthCheck = run;
        RunHealthCheckCommand.NotifyCanExecuteChanged();
    }

    private Task RunAsync() => _runHealthCheck?.Invoke() ?? Task.CompletedTask;

    public QuickAction ClearFaultCodes { get; } = new(Text.Get("Overview.Action.Clear"), IsEnabled: false, Text.Get("Overview.NotYet"));

    public QuickAction ResetServiceReminder { get; } = new(Text.Get("Overview.Action.Reset"), IsEnabled: false, Text.Get("Overview.NotYet"));

    public QuickAction RegisterBattery { get; } = new(Text.Get("Overview.Action.Battery"), IsEnabled: false, Text.Get("Overview.ComingLater"));

    /// <summary>Reads what the screen shows. A reading that fails or isn't available becomes "not available", never an error on screen.</summary>
    public async Task LoadAsync(CancellationToken ct)
    {
        LastCheck? check = null;
        var checkReadable = true;
        try
        {
            check = await session.Store.ReadLastCheckAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            checkReadable = false;
        }

        if (!checkReadable)
        {
            LastCheckText = Text.Get("Overview.LastCheck.Unavailable");
            ProblemsCardText = Text.Get("Overview.NotAvailable");
            ProblemsDetailText = "";
        }
        else if (check is null)
        {
            LastCheckText = Text.Get("Overview.LastCheck.None");
            ProblemsCardText = Text.Get("Overview.LastCheck.None");
            ProblemsDetailText = "";
        }
        else
        {
            LastCheckText = Text.Format("Overview.LastCheck", When(check.At), ProblemsSummary(check));
            ProblemsCardText = CardSummary(check);
            ProblemsDetailText = check.Units switch
            {
                <= 0 => "",
                1 => Text.Get("Overview.Problems.Detail.One"),
                _ => Text.Format("Overview.Problems.Detail", check.Units),
            };
        }

        var label = session.IsDemo ? Text.Get("Overview.DemoLabel") : "";
        var volts = await TryAsync(async () => await session.Voltage.ReadVoltsAsync(ct));
        BatteryText = volts is { } v
            ? Text.Format("Overview.Battery", v.ToString("0.0", CultureInfo.InvariantCulture)) + label
            : Text.Get("Overview.NotAvailable");

        var items = await TryAsync(async () => await session.CbsDisplay.ReadAsync(ct));
        NextServiceText = items is { Count: > 0 } list
            ? Text.Format("Overview.Service.Item", list[0].Name, Distance(list[0].RemainingKm), list[0].RemainingDays) + label
            : Text.Get("Overview.NotAvailable");
    }

    private static async Task<T?> TryAsync<T>(Func<Task<T?>> read)
    {
        try
        {
            return await read();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return default;
        }
    }

    private string When(DateTimeOffset at)
    {
        var days = (time.GetUtcNow().UtcDateTime.Date - at.UtcDateTime.Date).Days;
        return days <= 0 ? Text.Get("Overview.Today") : days == 1 ? Text.Get("Overview.Yesterday") : Text.Format("Overview.DaysAgo", days);
    }

    /// <summary>"2 problems found" (information-only codes are not counted), or "no problems found" only when the check really covered everything.</summary>
    private static string ProblemsSummary(LastCheck check) => check.Faults switch
    {
        1 => Text.Get("Overview.Problems.One"),
        > 1 => Text.Format("Overview.Problems.Many", check.Faults),
        _ => Text.Get(check.Verdict switch
        {
            Verdict.AllClear => "Overview.Problems.None",
            Verdict.InfoOnly => "Overview.Problems.InfoOnly",
            _ => "Overview.Problems.Incomplete",
        }),
    };

    private static string CardSummary(LastCheck check) => check.Faults switch
    {
        1 => Text.Get("Overview.Attention.One"),
        > 1 => Text.Format("Overview.Attention.Many", check.Faults),
        _ => Text.Get(check.Verdict switch
        {
            Verdict.AllClear => "Overview.NoProblems",
            Verdict.InfoOnly => "Overview.InfoOnly",
            _ => "Overview.NotEverything",
        }),
    };

    private string Distance(int kilometres) => units == DistanceUnit.Miles
        ? Text.Format("Overview.Distance.Mi", (int)Math.Round(kilometres / KilometresPerMile))
        : Text.Format("Overview.Distance.Km", kilometres);
}
