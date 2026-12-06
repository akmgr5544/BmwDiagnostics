using Diag.Protocols.Uds;

namespace Diag.Services.Actions;

/// <summary>
/// The only way to change the car. Only the safety gate creates one, and only while an action runs after every check
/// and confirmation has passed. When the action said there was nothing to change, the gate hands over a context that
/// refuses every write.
/// </summary>
public sealed class WriteContext
{
    private readonly UdsClient _client;
    private readonly bool _allowed;
    private readonly List<byte> _unitsWrittenTo = [];

    internal WriteContext(UdsClient client, bool allowed)
    {
        _client = client;
        _allowed = allowed;
    }

    /// <summary>
    /// The units a clear was sent to, in order. A unit is listed as soon as the clear is about to be sent: if the answer
    /// is lost the unit may still have been cleared, so it is never left off this list.
    /// </summary>
    public IReadOnlyList<byte> UnitsWrittenTo => [.. _unitsWrittenTo];

    /// <summary>Clears the stored fault codes of one control unit.</summary>
    public async Task ClearFaultsAsync(byte unit, CancellationToken ct)
    {
        if (!_allowed)
        {
            throw new InvalidOperationException("This action said there was nothing to change, so it may not write to the car.");
        }

        _unitsWrittenTo.Add(unit);
        await _client.ClearDiagnosticInformationAsync(unit, ct);
    }
}
