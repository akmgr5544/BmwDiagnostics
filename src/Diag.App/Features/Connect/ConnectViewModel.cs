using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Resources;
using Diag.App.Session;
using Diag.Protocols.Hsfz;
using Diag.Services.Connection;

namespace Diag.App.Features.Connect;

public enum ConnectState
{
    Ready,
    Searching,
    Found,
    NoCar,
    Connecting,
    Failed,
}

/// <summary>
/// The Connect screen: plug in the cable, switch the ignition on, find the car, connect. Everything shown is built from
/// masked values; the full VIN never appears. Connecting only reads information.
/// </summary>
public sealed partial class ConnectViewModel : ObservableObject
{
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(3);

    private readonly ICarFinder _finder;
    private readonly IAdapterDetector _adapters;
    private readonly ISessionOpener _opener;
    private VehicleAnnouncement? _found;
    private CancellationTokenSource? _cts;

    public ConnectViewModel(ICarFinder finder, IAdapterDetector adapters, ISessionOpener opener)
    {
        _finder = finder;
        _adapters = adapters;
        _opener = opener;
        SearchCommand = new AsyncRelayCommand(SearchAsync, () => !IsBusy);
        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => State == ConnectState.Found);
        UseDemoCommand = new AsyncRelayCommand(UseDemoAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        Hints = [Text.Get("Connect.Hint.Ignition"), Text.Get("Connect.Hint.Cable"), Text.Get("Connect.Hint.Usb")];
        RefreshAdapter();
    }

    /// <summary>Raised with the open session when connecting (or the demo) succeeds.</summary>
    public event EventHandler<AppSession>? SessionOpened;

    public IAsyncRelayCommand SearchCommand { get; }

    public IAsyncRelayCommand ConnectCommand { get; }

    public IAsyncRelayCommand UseDemoCommand { get; }

    public IRelayCommand CancelCommand { get; }

    [ObservableProperty]
    public partial ConnectState State { get; private set; }

    [ObservableProperty]
    public partial string AdapterText { get; private set; } = "";

    [ObservableProperty]
    public partial bool CableDetected { get; private set; }

    /// <summary><c>VIN WBA…0001 · gateway 169.254.12.7</c> once a car is found.</summary>
    [ObservableProperty]
    public partial string? FoundCarText { get; private set; }

    [ObservableProperty]
    public partial string? ErrorText { get; private set; }

    /// <summary>The technical reason (for example the exception text), shown small and muted under the message. Empty when there is none.</summary>
    [ObservableProperty]
    public partial string? ErrorDetail { get; private set; }

    /// <summary>The three plain-language things to check when no car is found.</summary>
    public IReadOnlyList<string> Hints { get; }

    public bool IsReady => State == ConnectState.Ready;

    public bool IsSearching => State == ConnectState.Searching;

    public bool IsFound => State == ConnectState.Found;

    public bool IsConnecting => State == ConnectState.Connecting;

    public bool IsBusy => State is ConnectState.Searching or ConnectState.Connecting;

    /// <summary>The hints card and the "no car" text show only after a search that found no car.</summary>
    public bool ShowHints => State == ConnectState.NoCar;

    /// <summary>A car was found (or the demo started) but connecting failed: show the error and a Try again button.</summary>
    public bool ShowConnectFailure => State == ConnectState.Failed;

    public string SearchButtonText => Text.Get(State == ConnectState.Ready ? "Connect.Search" : "Connect.TryAgain");

    partial void OnStateChanged(ConnectState value)
    {
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(IsFound));
        OnPropertyChanged(nameof(IsConnecting));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(ShowHints));
        OnPropertyChanged(nameof(ShowConnectFailure));
        OnPropertyChanged(nameof(SearchButtonText));
        SearchCommand.NotifyCanExecuteChanged();
        ConnectCommand.NotifyCanExecuteChanged();
        UseDemoCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    private void RefreshAdapter()
    {
        var name = _adapters.DetectAdapterName();
        CableDetected = name is not null;
        AdapterText = name is null ? Text.Get("Connect.NoCable") : Text.Format("Connect.CableDetected", name);
    }

    private async Task SearchAsync()
    {
        if (IsBusy)
        {
            return; // a second click (or call) while already working is ignored
        }

        RefreshAdapter();
        _found = null;
        FoundCarText = null;
        ErrorText = null;
        ErrorDetail = null;
        State = ConnectState.Searching;
        using var cts = _cts = new CancellationTokenSource();
        try
        {
            var cars = await _finder.FindAsync(SearchTimeout, cts.Token);
            if (cars.Count > 0)
            {
                _found = cars[0];
                FoundCarText = Text.Format("Connect.FoundCar", VinFormat.Mask(_found.Vin), _found.Address);
                State = ConnectState.Found;
            }
            else
            {
                ErrorText = Text.Get("Connect.NoCar");
                State = ConnectState.NoCar;
            }
        }
        catch (OperationCanceledException)
        {
            State = ConnectState.Ready;
        }
        catch (Exception)
        {
            // Any failure while looking (for example a socket error because the network permission is missing) is "no car found".
            ErrorText = Text.Get("Connect.NoCar");
            State = ConnectState.NoCar;
        }
        finally
        {
            _cts = null;
        }
    }

    private async Task ConnectAsync()
    {
        if (State != ConnectState.Found || _found is not { } car)
        {
            return; // only one connect at a time, and only for a car that was found
        }

        ErrorDetail = null;
        State = ConnectState.Connecting;
        using var cts = _cts = new CancellationTokenSource();
        try
        {
            var session = await _opener.OpenRealAsync(car, cts.Token);
            State = ConnectState.Ready;
            SessionOpened?.Invoke(this, session);
        }
        catch (OperationCanceledException)
        {
            State = ConnectState.Found;
        }
        catch (Exception ex)
        {
            ErrorText = Text.Get("Connect.Failed");
            ErrorDetail = ex.Message.Replace(car.Vin, VinFormat.Mask(car.Vin), StringComparison.OrdinalIgnoreCase);
            State = ConnectState.Failed;
        }
        finally
        {
            _cts = null;
        }
    }

    private async Task UseDemoAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorDetail = null;
        State = ConnectState.Connecting;
        using var cts = _cts = new CancellationTokenSource();
        try
        {
            var session = await _opener.OpenDemoAsync(cts.Token);
            State = ConnectState.Ready;
            SessionOpened?.Invoke(this, session);
        }
        catch (OperationCanceledException)
        {
            State = ConnectState.Ready;
        }
        catch (Exception ex)
        {
            ErrorText = Text.Get("Connect.Failed");
            ErrorDetail = ex.Message;
            State = ConnectState.Failed;
        }
        finally
        {
            _cts = null;
        }
    }

    private void Cancel() => _cts?.Cancel();
}
