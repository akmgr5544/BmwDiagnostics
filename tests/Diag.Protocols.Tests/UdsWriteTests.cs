using Diag.Protocols.Uds;
using static Diag.Protocols.Tests.FakeTransport;

namespace Diag.Protocols.Tests;

public class UdsWriteTests
{
    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    private static UdsClient ClientFor(FakeTransport transport) =>
        new(transport) { BusyRetryDelay = TimeSpan.Zero };

    [Fact]
    public async Task Clear_SendsAllGroupsRequest()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x54));

        await ClientFor(transport).ClearDiagnosticInformationAsync(0x12, Ct());

        var sent = Assert.Single(transport.Sent);
        Assert.Equal(0x12, sent.Target);
        Assert.Equal(new byte[] { 0x14, 0xFF, 0xFF, 0xFF }, sent.Data.ToArray());
    }

    [Fact]
    public async Task Clear_NegativeResponse_ThrowsWithCode()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x7F, 0x14, 0x22));

        var ex = await Assert.ThrowsAsync<UdsNegativeResponseException>(
            () => ClientFor(transport).ClearDiagnosticInformationAsync(0x12, Ct()));

        Assert.Equal(0x22, ex.ResponseCode);
    }

    [Fact]
    public async Task Busy_ThenAnswer_RetriesAndSucceeds()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x7F, 0x19, 0x21));
        transport.OnNextRequest(Reply(0x12, 0x59, 0x02, 0xFF));

        var dtcs = await ClientFor(transport).ReadDtcsAsync(0x12, Ct());

        Assert.Empty(dtcs);
        Assert.Equal(2, transport.Sent.Count);
    }

    [Fact]
    public async Task Busy_Exhausted_ThrowsBusyAfterRetries()
    {
        var transport = new FakeTransport();
        for (var i = 0; i < 3; i++)
        {
            transport.OnNextRequest(Reply(0x12, 0x7F, 0x19, 0x21));
        }

        var client = ClientFor(transport);
        client.BusyRetries = 2;

        var ex = await Assert.ThrowsAsync<UdsNegativeResponseException>(() => client.ReadDtcsAsync(0x12, Ct()));

        Assert.Equal(0x21, ex.ResponseCode);
        Assert.Equal(3, transport.Sent.Count);
    }

    [Fact]
    public async Task ResponsePending_MoreThanCap_ThrowsPendingTimeout()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(
            Reply(0x12, 0x7F, 0x19, 0x78),
            Reply(0x12, 0x7F, 0x19, 0x78),
            Reply(0x12, 0x7F, 0x19, 0x78),
            Reply(0x12, 0x7F, 0x19, 0x78));
        var client = ClientFor(transport);
        client.MaxResponsePending = 3;

        await Assert.ThrowsAsync<UdsResponsePendingTimeoutException>(() => client.ReadDtcsAsync(0x12, Ct()));

        Assert.Single(transport.Sent);
    }
}
