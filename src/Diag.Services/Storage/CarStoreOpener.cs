
namespace Diag.Services.Storage;

/// <summary>Opens a car's data file in the data folder.</summary>
public interface ICarStoreOpener
{
    Task<CarStore> OpenAsync(string dataDir, string vin, CancellationToken ct);
}

public sealed class CarStoreOpener(TimeProvider time) : ICarStoreOpener
{
    public Task<CarStore> OpenAsync(string dataDir, string vin, CancellationToken ct) =>
        CarStore.OpenAsync(CarStorePaths.FileFor(dataDir, vin), vin, time, ct);
}
