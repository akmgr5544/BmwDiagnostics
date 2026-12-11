using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Features.HealthCheck;
using Diag.App.Resources;
using Diag.App.Shell;
using Diag.Knowledge.Model;
using Diag.Services.HealthCheck;
using Diag.Services.HealthCheck.Model;

namespace Diag.App.Features.Problems;

/// <summary>One numbered line of the "Common causes" list.</summary>
public sealed record CauseItem(int Number, string Text);

/// <summary>
/// The Problem detail screen: one fault from the latest report in plain words, plus a panel for a mechanic. Only what the knowledge
/// pack says is shown: a code it doesn't describe says so and hides the Meaning, Causes, Advice and Seriousness sections. The full VIN
/// never appears (the masked one is passed in). Nothing here writes to the car.
/// </summary>
public sealed partial class ProblemDetailViewModel : ObservableObject
{
    private readonly ModuleResult _module;
    private readonly FoundFault _fault;
    private readonly string _maskedVin;
    private readonly INavigator _navigator;
    private readonly IClipboardService? _clipboard;

    public ProblemDetailViewModel(ProblemRow row, ModuleResult module, string maskedVin, bool expertMode, INavigator navigator, IClipboardService? clipboard)
    {
        _module = module;
        _fault = row.Fault ?? throw new ArgumentException("A Problem detail needs a fault row.", nameof(row));
        _maskedVin = maskedVin;
        _navigator = navigator;
        _clipboard = clipboard;

        var info = _fault.Info;
        PillText = row.PillText;
        Severity = _fault.Severity;
        Title = HealthReportWording.FaultTitle(_fault);
        var unitName = HealthReportWording.UnitName(module);
        Code = _fault.Dtc.CodeText;
        ReportedBy = Text.Format("Problem.ReportedBy", unitName, Code);
        IsDescribed = info is not null;

        Seriousness = Clean(info?.Seriousness);
        Meaning = Clean(info?.Meaning);
        Advice = Clean(info?.Advice);
        Causes = [.. (info?.Causes ?? []).Select(c => Clean(c)).Where(c => c is not null).Select((c, i) => new CauseItem(i + 1, c!))];

        ControlUnit = Text.Format("Problem.Unit.Value", unitName, module.Address);
        IsActive = _fault.Dtc.IsActive;
        Status = Text.Get(IsActive ? "Problem.Status.Active" : "Problem.Status.Stored");
        ShowRawStatus = expertMode;
        RawStatus = $"0x{(byte)_fault.Dtc.Status:X2}";

        BackCommand = new RelayCommand(_navigator.Back);
        CopyForMechanicCommand = new AsyncRelayCommand(CopyAsync);
        ClearThisCodeCommand = new RelayCommand(() => { }, () => false);
    }

    public string PillText { get; }

    public Severity Severity { get; }

    public string Title { get; }

    public string ReportedBy { get; }

    public bool IsDescribed { get; }

    public string UndescribedText => Text.Get("Problem.Undescribed");

    /// <summary>Null when the pack has no seriousness text for this code.</summary>
    public string? Seriousness { get; }

    public string? Meaning { get; }

    public string? Advice { get; }

    public IReadOnlyList<CauseItem> Causes { get; }

    public bool HasSeriousness => Seriousness is not null;

    public bool HasMeaning => Meaning is not null;

    public bool HasAdvice => Advice is not null;

    public bool HasCauses => Causes.Count > 0;

    /// <summary>Any of Meaning, Causes or Advice is there, so the description card is worth showing.</summary>
    public bool HasDescription => HasMeaning || HasCauses || HasAdvice;

    public string Code { get; }

    public string ControlUnit { get; }

    public bool IsActive { get; }

    public string Status { get; }

    public bool ShowRawStatus { get; }

    public string RawStatus { get; }

    public string TimesSeen => Text.Get("Problem.NotAvailable");

    public string FirstSeen => Text.Get("Problem.NotAvailable");

    public string LastSeen => Text.Get("Problem.NotAvailable");

    public string ClearThisCodeNote => Text.Get("Problem.Clear.Note");

    public IRelayCommand BackCommand { get; }

    public IAsyncRelayCommand CopyForMechanicCommand { get; }

    /// <summary>Always off in this version; the note says why.</summary>
    public IRelayCommand ClearThisCodeCommand { get; }

    /// <summary>The plain text "Copy for mechanic" puts on the clipboard. Holds the masked VIN only.</summary>
    internal string BuildCopyText()
    {
        var text = new StringBuilder();
        text.AppendLine(Text.Get("Problem.Copy.Header"));
        text.AppendLine(Text.Format("Problem.Copy.Car", _maskedVin));
        Line(text, "Problem.Code", Code);
        Line(text, "Problem.Unit", ControlUnit);
        Line(text, "Problem.Status", Status);
        if (ShowRawStatus)
        {
            Line(text, "Problem.Raw", RawStatus);
        }

        text.AppendLine(Title);
        if (Meaning is not null)
        {
            Line(text, "Problem.Means", Meaning);
        }

        return text.ToString();
    }

    private static void Line(StringBuilder text, string labelKey, string value) =>
        text.AppendLine(Text.Format("Problem.Copy.Line", Text.Get(labelKey), value));

    /// <summary>"Copied" after a successful copy, a plain message when it could not be copied, empty before.</summary>
    [ObservableProperty]
    public partial string CopyStatus { get; private set; } = "";

    public bool HasCopyStatus => CopyStatus.Length > 0;

    partial void OnCopyStatusChanged(string value) => OnPropertyChanged(nameof(HasCopyStatus));

    private async Task CopyAsync()
    {
        CopyStatus = "";
        try
        {
            if (_clipboard is null)
            {
                CopyStatus = Text.Get("Problem.Copy.Failed");
                return;
            }

            await _clipboard.SetTextAsync(BuildCopyText());
            CopyStatus = Text.Get("Problem.Copy.Done");
        }
        catch (Exception)
        {
            CopyStatus = Text.Get("Problem.Copy.Failed");
        }
    }

    private static string? Clean(LocalizedText? value)
    {
        var text = value?.Get(LocalizedText.English);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
