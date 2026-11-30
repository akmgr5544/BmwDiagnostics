using System.Text;
using Diag.Protocols.Uds;
using static Diag.Protocols.Tests.FakeTransport;

namespace Diag.Protocols.Tests;

public class UdsClientTests
{
    private const string Vin = "WBA00000000000001";

    private static byte[] VinResponse() => [0x62, 0xF1, 0x90, .. Encoding.ASCII.GetBytes(Vin)];

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    [Fact]
    public async Task ReadVin_PositiveResponse_ReturnsVin()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x10, VinResponse()));
        var client = new UdsClient(transport);

        var vin = await client.ReadVinAsync(0x10, Ct());

        Assert.Equal(Vin, vin);
        var sent = Assert.Single(transport.Sent);
        Assert.Equal(0xF4, sent.Source);
        Assert.Equal(0x10, sent.Target);
        Assert.Equal(new byte[] { 0x22, 0xF1, 0x90 }, sent.Data.ToArray());
    }

    [Fact]
    public async Task ResponsePendingThreeTimes_ThenPositive_ReturnsResult()
    {
        var transport = new FakeTransport();
        var step = TimeSpan.FromMilliseconds(50);
        transport.OnNextRequest(
            Reply(step, 0x10, 0x7F, 0x22, 0x78),
            Reply(TimeSpan.FromMilliseconds(300), 0x10, 0x7F, 0x22, 0x78),
            Reply(TimeSpan.FromMilliseconds(300), 0x10, 0x7F, 0x22, 0x78),
            Reply(TimeSpan.FromMilliseconds(300), 0x10, VinResponse()));
        var client = new UdsClient(transport)
        {
            P2 = TimeSpan.FromMilliseconds(250),
            P2Star = TimeSpan.FromMilliseconds(600),
        };

        var vin = await client.ReadVinAsync(0x10, Ct());

        Assert.Equal(Vin, vin);
    }

    [Fact]
    public async Task NegativeResponse31_ThrowsWithServiceAndCode()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x10, 0x7F, 0x22, 0x31));
        var client = new UdsClient(transport);

        var ex = await Assert.ThrowsAsync<UdsNegativeResponseException>(
            () => client.ReadDataByIdentifierAsync(0x10, 0xAABB, Ct()));

        Assert.Equal(0x22, ex.ServiceId);
        Assert.Equal(0x31, ex.ResponseCode);
        Assert.Contains("request out of range", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResponseFromOtherEcu_IsSkipped()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(
            Reply(0x40, 0x62, 0xF1, 0x90, 0x00),
            Reply(0x10, VinResponse()));
        var client = new UdsClient(transport);

        var vin = await client.ReadVinAsync(0x10, Ct());

        Assert.Equal(Vin, vin);
    }

    [Fact]
    public async Task NoResponse_ThrowsTimeoutAfterP2()
    {
        var transport = new FakeTransport();
        var client = new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(100) };

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => client.ReadVinAsync(0x10, Ct()));

        Assert.Contains("0x10", ex.Message);
    }

    [Fact]
    public async Task ReadDataByIdentifier_StaleAnswerForOtherDid_IsSkipped()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(
            Reply(0x10, 0x62, 0x12, 0x34, 0x01),
            Reply(0x10, VinResponse()));
        var client = new UdsClient(transport);

        var vin = await client.ReadVinAsync(0x10, Ct());

        Assert.Equal(Vin, vin);
    }

    [Fact]
    public async Task UnrelatedTrafficFasterThanP2_DoesNotExtendTimeout()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest([.. Enumerable.Range(0, 40).Select(_ => Reply(TimeSpan.FromMilliseconds(50), 0x40, 0x62, 0x00, 0x00))]);
        var client = new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(300) };
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutException>(() => client.ReadVinAsync(0x10, Ct()));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task ResponsePendingThenSilence_ThrowsPendingTimeout()
    {
        // The unit proved it exists ("response pending"), then never answered: callers must be able to tell this
        // apart from an address that never answered at all.
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x30, 0x7F, 0x19, 0x78));
        var client = new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(100), P2Star = TimeSpan.FromMilliseconds(150) };

        var ex = await Assert.ThrowsAsync<UdsResponsePendingTimeoutException>(() => client.ReadDtcsAsync(0x30, Ct()));

        Assert.IsAssignableFrom<TimeoutException>(ex);
    }

    [Fact]
    public async Task NoAnswerAtAll_ThrowsPlainTimeout()
    {
        var client = new UdsClient(new FakeTransport()) { P2 = TimeSpan.FromMilliseconds(100) };

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => client.ReadDtcsAsync(0x30, Ct()));

        Assert.IsNotType<UdsResponsePendingTimeoutException>(ex);
    }
}
