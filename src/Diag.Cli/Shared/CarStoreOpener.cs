
using Diag.Services.Storage;

namespace Diag.Cli.Shared;

/// <summary>Opens a car's data file in the data folder.</summary>
internal interface ICarStoreOpener
{
    Task<CarStore> OpenAsync(string dataDir, string vin, CancellationToken ct);
}

internal sealed class CarStoreOpener(TimeProvider time) : ICarStoreOpener
{
    public Task<CarStore> OpenAsync(string dataDir, string vin, CancellationToken ct) =>
        CarStore.OpenAsync(CarStorePaths.FileFor(dataDir, vin), vin, time, ct);
}
