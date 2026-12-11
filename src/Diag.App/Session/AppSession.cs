using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.CbsReset;
using Diag.Services.Connection;
using Diag.Services.Providers;
using Diag.Services.Storage;

namespace Diag.App.Session;

/// <summary>
/// One connection to a car (or to the demo car) and everything the screens need from it. Disposing it closes the connection,
/// stops the demo simulator and releases the car's data file.
/// </summary>
public sealed class AppSession : IAsyncDisposable
{
    private readonly CarConnection _connection;
    private bool _disposed;

    internal AppSession(
        CarConnection connection,
        byte gatewayUnit,
        string vin,
        string gatewayText,
        bool isDemo,
        CarStore store,
        KnowledgePack pack,
        IBatteryVoltageSource voltage,
        IIgnitionStateSource ignition,
        ICbsSource cbs,
        ICbsSource cbsDisplay,
        string dataFolder)
    {
        _connection = connection;
        GatewayUnit = gatewayUnit;
        Vin = vin;
        GatewayText = gatewayText;
        IsDemo = isDemo;
        Store = store;
        Pack = pack;
        Voltage = voltage;
        Ignition = ignition;
        Cbs = cbs;
        CbsDisplay = cbsDisplay;
        DataFolder = dataFolder;
    }

    public UdsClient Client => _connection.Session.Client;

    public byte GatewayUnit { get; }

    /// <summary>The full VIN. It identifies the car's data file and must never be put on a screen: use <see cref="MaskedVin"/>.</summary>
    public string Vin { get; }

    /// <summary>The VIN as <c>WBA…0001</c>.</summary>
    public string MaskedVin => VinFormat.Mask(Vin);

    /// <summary>The gateway's IP address, or <c>demo</c> for the demo car.</summary>
    public string GatewayText { get; }

    public bool IsDemo { get; }

    public CarStore Store { get; }

    public KnowledgePack Pack { get; }

    public IBatteryVoltageSource Voltage { get; }

    public IIgnitionStateSource Ignition { get; }

    /// <summary>The service-reminder source for guided actions (its reads may be consumed, as a reset reads "before" and "after").</summary>
    public ICbsSource Cbs { get; }

    /// <summary>The same values for screens that only show them: reading it never changes what <see cref="Cbs"/> will return.</summary>
    public ICbsSource CbsDisplay { get; }

    /// <summary>The folder this session's car file lives in (the demo folder for the demo car).</summary>
    public string DataFolder { get; }

    /// <summary>True once <see cref="DisposeAsync"/> has been called: the connection and the car's data file must no longer be used.</summary>
    public bool IsClosed => Volatile.Read(ref _disposed);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await Store.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
