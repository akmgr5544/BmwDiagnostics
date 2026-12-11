using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Features.Connect;
using Diag.App.Features.HealthCheck;
using Diag.App.Features.Overview;
using Diag.App.Resources;
using Diag.App.Session;

namespace Diag.App.Shell;

/// <summary>
/// The window's state: which screen is shown, the sidebar, the connection box and the DEMO banner. Before a car is connected
/// the Connect screen is shown and every sidebar item is off. Once connected, Overview is on, plus every item whose screen was registered with <see cref="RegisterScreen"/>.
/// Screens are shown with <see cref="Navigate"/> and left with <see cref="Back"/>.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, INavigator
{
    private static readonly (string Key, string TitleKey, string IconKey)[] Entries =
    [
        ("overview", "Nav.Overview", "LayoutDashboard"),
        ("health-check", "Nav.HealthCheck", "Activity"),
        ("problems", "Nav.Problems", "TriangleAlert"),
        ("live-data", "Nav.LiveData", "Gauge"),
        ("service", "Nav.Service", "Wrench"),
        ("settings", "Nav.Settings", "Settings"),
    ];

    private readonly ConnectViewModel _connect;
    private readonly Func<AppSession, OverviewViewModel> _overviewFactory;
    private readonly IOperationTracker _tracker;
    private readonly Func<AppSession, INavigator, HealthCheckViewModel>? _healthCheckFactory;
    private readonly Dictionary<string, ObservableObject> _screens = [];
    private readonly List<(ObservableObject Screen, string? Key)> _history = [];
    private NavigationItem? _selectedItem;
    private bool _selectingQuietly;

    public ShellViewModel(ConnectViewModel connect, Func<AppSession, OverviewViewModel> overviewFactory,
        IOperationTracker tracker,
        Func<AppSession, INavigator, HealthCheckViewModel>? healthCheckFactory = null)
    {
        _healthCheckFactory = healthCheckFactory;
        _connect = connect;
        _overviewFactory = overviewFactory;
        _tracker = tracker;
        DisconnectCommand = new AsyncRelayCommand(DisconnectAsync, () => IsConnected);
        Current = connect;
        Items = BuildItems(connected: false);
        StatusTitle = Text.Get("Shell.NotConnected");
        StatusText = Text.Get("Shell.PressLook");
        CarName = Text.Get("Shell.NotConnected");
        CardLine = Text.Get("Shell.PressLook");
        connect.SessionOpened += OnConnectSessionOpened;
    }

    /// <summary>The screen shown in the main area.</summary>
    [ObservableProperty]
    public partial ObservableObject Current { get; private set; }

    public AppSession? Session { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<NavigationItem> Items { get; private set; }

    /// <summary>The selected sidebar item. A disabled item can't be selected: the old selection stays.</summary>
    public NavigationItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (value is { IsEnabled: false })
            {
                OnPropertyChanged(nameof(SelectedItem)); // tell the list to go back to the old selection
                return;
            }

            if (SetProperty(ref _selectedItem, value) && !_selectingQuietly
                && value is not null && _screens.TryGetValue(value.Key, out var screen))
            {
                _history.Clear(); // the sidebar jumps between top-level screens: nothing to go back to
                Current = screen;
            }
        }
    }

    /// <summary>Makes <paramref name="key"/>'s sidebar item usable and shows <paramref name="screen"/> when it is selected. Ignored while not connected.</summary>
    public void RegisterScreen(string key, ObservableObject screen)
    {
        if (!IsConnected)
        {
            return; // no car, no screens: ignored on purpose
        }

        var old = _screens.GetValueOrDefault(key);
        _screens[key] = screen;

        if (old is not null && ReferenceEquals(Current, old))
        {
            Current = screen; // replacing the screen that is showing
        }

        var selectedKey = _selectedItem?.Key;
        Items = BuildItems(connected: true);
        SelectQuietly(selectedKey);
    }

    /// <summary>
    /// Shows <paramref name="screen"/>; <see cref="Back"/> returns to the one shown before. With a key, that sidebar item is selected too.
    /// Re-selecting the already-selected sidebar item does nothing, so a detail screen's own Back button is the way out.
    /// </summary>
    public void Navigate(ObservableObject screen, string? selectedKey = null)
    {
        if (!ReferenceEquals(Current, screen))
        {
            _history.Add((Current, _selectedItem?.Key)); // remember which sidebar item was selected, so Back restores it
            Current = screen;
        }

        if (selectedKey is not null)
        {
            SelectQuietly(selectedKey);
        }
    }

    /// <summary>Goes back to the previous screen. Does nothing when there is none.</summary>
    public void Back()
    {
        if (_history.Count == 0)
        {
            return;
        }

        var (previous, key) = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        Current = previous;
        SelectQuietly(key);
    }

    private void SelectQuietly(string? key)
    {
        _selectingQuietly = true;
        try
        {
            SelectedItem = key is null ? null : Items.FirstOrDefault(i => i.Key == key);
        }
        finally
        {
            _selectingQuietly = false;
        }
    }

    [ObservableProperty]
    public partial bool IsDemo { get; private set; }

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    /// <summary>The Disconnect button: closes the connection and goes back to the Connect screen. Off until a car is connected.</summary>
    public IAsyncRelayCommand DisconnectCommand { get; }

    partial void OnIsConnectedChanged(bool value) => DisconnectCommand.NotifyCanExecuteChanged();

    [ObservableProperty]
    public partial string StatusTitle { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; }

    /// <summary>The car card's first line: "Demo car" / "Your car" (same wording as the Overview header), or "Not connected".</summary>
    [ObservableProperty]
    public partial string CarName { get; private set; }

    /// <summary>The car card's second line: the connection state when connected, the hint to press Look for my car when not.</summary>
    [ObservableProperty]
    public partial string CardLine { get; private set; }

    /// <summary>Shows the Overview for a newly opened session. A session that was open before is closed first.</summary>
    public async Task OnSessionOpenedAsync(AppSession session)
    {
        var previous = Session;
        Session = session;
        if (previous is not null && !ReferenceEquals(previous, session))
        {
            await previous.DisposeAsync();
        }

        var overview = _overviewFactory(session);
        await overview.LoadAsync(CancellationToken.None);
        _screens.Clear();
        _history.Clear();
        _screens["overview"] = overview;
        if (_healthCheckFactory is not null)
        {
            var healthCheck = _healthCheckFactory(session, this); // one per session, kept so its report can be reopened
            _screens["health-check"] = healthCheck;
            overview.AttachRunHealthCheck(() => RunHealthCheckAsync(healthCheck));
            healthCheck.ReportShown += (_, _) => OnReportShown(session, healthCheck);
            healthCheck.ReportCompleted += async (_, _) => await OnReportCompletedAsync(session, healthCheck, overview);
        }

        Current = overview;
        Items = BuildItems(connected: true);
        SelectQuietly("overview");
        IsDemo = session.IsDemo;
        IsConnected = true;
        StatusTitle = Text.Get("Shell.Connected");
        CarName = Text.Get(session.IsDemo ? "Overview.DemoCar" : "Overview.YourCar");
        CardLine = StatusTitle;
        StatusText = session.IsDemo ? Text.Get("Shell.DemoLine") : Text.Format("Shell.CableLine", session.GatewayText);
    }

    /// <summary>The Overview's Run button: shows the Health check screen and starts a scan, unless one is already running (then it only shows the screen).</summary>
    private async Task RunHealthCheckAsync(HealthCheckViewModel healthCheck)
    {
        if (!_screens.ContainsValue(healthCheck))
        {
            return; // the session this screen belonged to is gone
        }

        Navigate(healthCheck, "health-check");
        if (healthCheck.State != HealthCheckState.Running)
        {
            await healthCheck.RunAsync();
        }
    }

    /// <summary>The report is on screen (its last-check record may still be saving): Problems can open it from now on.</summary>
    private void OnReportShown(AppSession session, HealthCheckViewModel healthCheck)
    {
        if (!ReferenceEquals(Session, session))
        {
            return;
        }

        if (!_screens.ContainsKey("problems"))
        {
            RegisterScreen("problems", healthCheck); // Problems opens the same report screen
        }
    }

    private async Task OnReportCompletedAsync(AppSession session, HealthCheckViewModel healthCheck, OverviewViewModel overview)
    {
        if (!ReferenceEquals(Session, session))
        {
            return; // a late report from a session that has been closed
        }

        try
        {
            OnReportShown(session, healthCheck); // already done when the report appeared; harmless to repeat
            await overview.LoadAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // The report is shown either way; the Overview just keeps its old text.
        }
    }

    /// <summary>Closes the session (if any) and goes back to the Connect screen. Harmless when nothing is connected.</summary>
    public async Task DisconnectAsync()
    {
        _tracker.CancelAll(); // anything still running on this connection (a scan) is told to stop; it notices the closed session

        var session = Session;
        Session = null;
        _screens.Clear();
        _history.Clear();
        Current = _connect;
        Items = BuildItems(connected: false);
        SelectedItem = null;
        IsDemo = false;
        IsConnected = false;
        StatusTitle = Text.Get("Shell.NotConnected");
        StatusText = Text.Get("Shell.PressLook");
        CarName = Text.Get("Shell.NotConnected");
        CardLine = Text.Get("Shell.PressLook");
        if (session is not null)
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>
    /// The window is closing. With nothing running it disconnects and says yes. While an operation runs it asks first
    /// (<see cref="CloseGuard"/>); on "no" nothing changes. On "yes" the operations are told to stop, the session stays open until
    /// they have finished (so they can record that they were interrupted), then it disconnects. Returns whether the window may close.
    /// </summary>
    public async Task<bool> PrepareToCloseAsync(CloseGuard guard)
    {
        if (!await guard.CanCloseAsync())
        {
            return false;
        }

        _tracker.CancelAll();
        await _tracker.WaitForIdleAsync(TimeSpan.FromSeconds(10)); // if one never ends, closing still goes ahead
        await DisconnectAsync();
        return true;
    }

    private async void OnConnectSessionOpened(object? sender, AppSession session)
    {
        try
        {
            await OnSessionOpenedAsync(session);
        }
        catch (Exception)
        {
            // If the Overview can't be built, don't leave a half-open session behind: go back to Connect.
            await DisconnectAsync();
        }
    }

    private IReadOnlyList<NavigationItem> BuildItems(bool connected) =>
    [
        .. Entries.Select(entry =>
        {
            var enabled = connected && (entry.Key == "overview" || _screens.ContainsKey(entry.Key));
            var note = enabled ? null : !connected ? "Nav.ConnectFirst" : entry.Key == "problems" ? "Nav.RunCheckFirst" : "Nav.NotYet";
            return new NavigationItem(entry.Key, entry.TitleKey, entry.IconKey, enabled, note);
        }),
    ];
}

/// <summary>What a feature screen needs to move around the shell: go to a screen, or back to the one before.</summary>
public interface INavigator
{
    void Navigate(ObservableObject screen, string? selectedKey = null);

    void Back();
}
