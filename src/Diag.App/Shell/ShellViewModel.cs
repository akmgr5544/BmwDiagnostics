using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Diag.App.Features.Connect;
using Diag.App.Features.Overview;
using Diag.App.Resources;
using Diag.App.Session;

namespace Diag.App.Shell;

/// <summary>
/// The window's state: which screen is shown, the sidebar, the connection box and the DEMO banner. Before a car is connected
/// the Connect screen is shown and every sidebar item is off. In this step of the build only Overview is on once connected.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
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
    private NavigationItem? _selectedItem;

    public ShellViewModel(ConnectViewModel connect, Func<AppSession, OverviewViewModel> overviewFactory, IOperationTracker tracker)
    {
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

            SetProperty(ref _selectedItem, value);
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
        Current = overview;
        Items = BuildItems(connected: true);
        SelectedItem = Items[0];
        IsDemo = session.IsDemo;
        IsConnected = true;
        StatusTitle = Text.Get("Shell.Connected");
        CarName = Text.Get(session.IsDemo ? "Overview.DemoCar" : "Overview.YourCar");
        CardLine = StatusTitle;
        StatusText = session.IsDemo ? Text.Get("Shell.DemoLine") : Text.Format("Shell.CableLine", session.GatewayText);
    }

    /// <summary>Closes the session (if any) and goes back to the Connect screen. Harmless when nothing is connected.</summary>
    public async Task DisconnectAsync()
    {
        var session = Session;
        Session = null;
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

    private static IReadOnlyList<NavigationItem> BuildItems(bool connected) =>
    [
        .. Entries.Select(entry =>
        {
            var enabled = connected && entry.Key == "overview";
            var note = enabled ? null : connected ? "Nav.NotYet" : "Nav.ConnectFirst";
            return new NavigationItem(entry.Key, entry.TitleKey, entry.IconKey, enabled, note);
        }),
    ];
}
