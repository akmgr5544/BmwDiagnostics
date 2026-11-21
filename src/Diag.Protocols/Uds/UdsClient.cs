using System.Text;
using Diag.Protocols.Transport;

namespace Diag.Protocols.Uds;

/// <summary>Request/response UDS (ISO 14229) over any <see cref="IDiagTransport"/>.</summary>
public sealed class UdsClient(IDiagTransport transport, byte testerAddress = 0xF4)
{
    private const byte NegativeResponse = 0x7F;
    private const byte ResponsePending = 0x78;
    private const byte ReadDataByIdentifier = 0x22;
    private const ushort VinDid = 0xF190;
    private const int VinLength = 17;

    /// <summary>Time to wait for the first answer.</summary>
    public TimeSpan P2 { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Time to wait after the control unit says "response pending".</summary>
    public TimeSpan P2Star { get; set; } = TimeSpan.FromSeconds(5);

    public Task<UdsResponse> SendAsync(byte target, ReadOnlyMemory<byte> request, CancellationToken ct) =>
        SendAsync(target, request, ReadOnlyMemory<byte>.Empty, ct);

    /// <summary>
    /// Sends a request and waits for its answer. A positive answer only counts when the bytes after the response
    /// service id start with <paramref name="echo"/> (e.g. the DID for 0x22), so stale answers to an earlier,
    /// timed-out request are skipped. The deadline is P2 from sending, moved to P2* only by "response pending".
    /// </summary>
    private async Task<UdsResponse> SendAsync(byte target, ReadOnlyMemory<byte> request, ReadOnlyMemory<byte> echo, CancellationToken ct)
    {
        if (request.IsEmpty)
        {
            throw new ArgumentException("A UDS request needs at least a service id.", nameof(request));
        }

        var sid = request.Span[0];
        await transport.SendAsync(testerAddress, target, request, ct);

        var deadline = DateTime.UtcNow + P2;
        while (true)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw Timeout(target);
            }

            using var window = CancellationTokenSource.CreateLinkedTokenSource(ct);
            window.CancelAfter(remaining);
            DiagMessage message;
            try
            {
                message = await transport.ReceiveAsync(window.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw Timeout(target);
            }

            var data = message.Data.Span;
            if (message.Source != target || data.IsEmpty)
            {
                continue;
            }

            if (data[0] == NegativeResponse && data.Length >= 3 && data[1] == sid)
            {
                if (data[2] == ResponsePending)
                {
                    deadline = DateTime.UtcNow + P2Star;
                    continue;
                }

                throw new UdsNegativeResponseException(sid, data[2]);
            }

            if (data[0] == (byte)(sid + 0x40) && data[1..].StartsWith(echo.Span))
            {
                return new UdsResponse(data[0], message.Data[1..]);
            }
        }
    }

    private static TimeoutException Timeout(byte target) => new($"The car did not answer in time (target 0x{target:X2}).");

    public async Task<byte[]> ReadDataByIdentifierAsync(byte target, ushort did, CancellationToken ct)
    {
        byte[] request = [ReadDataByIdentifier, (byte)(did >> 8), (byte)did];
        var response = await SendAsync(target, request, request.AsMemory(1), ct);
        return response.Data[2..].ToArray();
    }

    public async Task<string> ReadVinAsync(byte target, CancellationToken ct)
    {
        var bytes = await ReadDataByIdentifierAsync(target, VinDid, ct);
        var vin = Encoding.ASCII.GetString(bytes).Trim('\0', ' ');
        if (vin.Length != VinLength || !vin.All(char.IsAsciiLetterOrDigit))
        {
            throw new FormatException($"Control unit 0x{target:X2} returned an invalid VIN.");
        }

        return vin;
    }
}
