namespace Diag.Services.CbsReset;

/// <summary>Reads the car's service-reminder values.</summary>
public interface ICbsSource
{
    /// <summary>The items, or null when they can't be read.</summary>
    ValueTask<IReadOnlyList<CbsItem>?> ReadAsync(CancellationToken ct);
}
