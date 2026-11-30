using System.Text;
using Diag.Protocols.Transport;

namespace Diag.Protocols.Uds;

/// <summary>Request/response UDS (ISO 14229) over any <see cref="IDiagTransport"/>.</summary>
public sealed class UdsClient(IDiagTransport transport, byte testerAddress = 0xF4)
{
    private const byte NegativeResponse = 0x7F;
    private const byte ResponsePending = 0x78;
    private const byte ReadDataByIdentifier = 0x22;
    private const byte ReadDtcInformation = 0x19;
    private const byte ReportDtcByStatusMask = 0x02;
    private const int DtcRecordLength = 4;
    private const ushort VinDid = 0xF190;
    private const int VinLength = 17;

    /// <summary>
    /// The status bits that make a code a stored fault: testFailed, pending, confirmed (0x0D).
    /// Mask 0xFF also matches "test not completed" (0x10, 0x40): on a real F36 that returned every code each unit
    /// supports, about 2,000 records, instead of its 53 real faults.
    /// </summary>
    public const DtcStatus StoredFaultMask = DtcStatus.TestFailed | DtcStatus.Pending | DtcStatus.Confirmed;

    /// <summary>Time to wait for the first answer.</summary>
    public TimeSpan P2 { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Time to wait after the control unit says "response pending".</summary>
    public TimeSpan P2Star { get; set; } = TimeSpan.FromSeconds(5);

    public Task<UdsResponse> SendAsync(byte target, ReadOnlyMemory<byte> request, CancellationToken ct) =>
        SendAsync(target, request, ReadOnlyMemory<byte>.Empty, P2, ct);

    /// <summary>
    /// Sends a request and waits for its answer. A positive answer only counts when the bytes after the response
    /// service id start with <paramref name="echo"/> (e.g. the DID for 0x22), so stale answers to an earlier,
    /// timed-out request are skipped. The deadline is <paramref name="p2"/> from sending, moved to P2* only by
    /// "response pending".
    /// </summary>
    private async Task<UdsResponse> SendAsync(
        byte target, ReadOnlyMemory<byte> request, ReadOnlyMemory<byte> echo, TimeSpan p2, CancellationToken ct)
    {
        if (request.IsEmpty)
        {
            throw new ArgumentException("A UDS request needs at least a service id.", nameof(request));
        }

        var sid = request.Span[0];
        await transport.SendAsync(testerAddress, target, request, ct);

        var deadline = DateTime.UtcNow + p2;
        var sawPending = false;
        while (true)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw Timeout(target, sawPending);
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
                throw Timeout(target, sawPending);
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
                    sawPending = true;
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

    private static TimeoutException Timeout(byte target, bool sawPending) => sawPending
        ? new UdsResponsePendingTimeoutException(target)
        : new TimeoutException($"The car did not answer in time (target 0x{target:X2}).");

    public async Task<byte[]> ReadDataByIdentifierAsync(byte target, ushort did, CancellationToken ct)
    {
        byte[] request = [ReadDataByIdentifier, (byte)(did >> 8), (byte)did];
        var response = await SendAsync(target, request, request.AsMemory(1), P2, ct);
        return response.Data[2..].ToArray();
    }

    /// <summary>Reads the stored faults (ReadDTCInformation 0x19, reportDTCByStatusMask, <see cref="StoredFaultMask"/>).</summary>
    public Task<IReadOnlyList<DtcRecord>> ReadDtcsAsync(byte target, CancellationToken ct) =>
        ReadDtcsAsync(target, P2, ct);

    /// <summary>
    /// Reads the stored faults: codes whose status has testFailed, pending or confirmed set.
    /// <paramref name="firstResponseTimeout"/> replaces P2 for this request only; P2* after "response pending" is unchanged.
    /// Records without those bits are dropped even if the unit sends them: units don't all honour the mask.
    /// </summary>
    public async Task<IReadOnlyList<DtcRecord>> ReadDtcsAsync(
        byte target, TimeSpan firstResponseTimeout, CancellationToken ct)
    {
        byte[] request = [ReadDtcInformation, ReportDtcByStatusMask, (byte)StoredFaultMask];
        var response = await SendAsync(target, request, request.AsMemory(1, 1), firstResponseTimeout, ct);

        // Data after 0x59: sub-function echo, availability mask, then 4-byte records <hi> <mid> <lo> <status>.
        var data = response.Data.Span;
        if (data.Length < 2 || (data.Length - 2) % DtcRecordLength != 0)
        {
            throw new FormatException($"Control unit 0x{target:X2} sent a fault list in an unexpected format.");
        }

        var records = new List<DtcRecord>((data.Length - 2) / DtcRecordLength);
        for (var i = 2; i < data.Length; i += DtcRecordLength)
        {
            var code = (uint)(data[i] << 16 | data[i + 1] << 8 | data[i + 2]);
            var status = (DtcStatus)data[i + 3];
            if ((status & StoredFaultMask) != 0)
            {
                records.Add(new DtcRecord(code, status));
            }
        }

        return records;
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
