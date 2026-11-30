using System.Diagnostics;
using Diag.Protocols.Uds;
using static Diag.Protocols.Tests.FakeTransport;

namespace Diag.Protocols.Tests;

public class UdsDtcTests
{
    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    [Fact]
    public async Task ReadDtcs_TwoRecords_ParsesCodesAndStatus()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x59, 0x02, 0xFF, 0x12, 0xA4, 0xB1, 0x09, 0x80, 0x1C, 0x20, 0x08));
        var client = new UdsClient(transport);

        var dtcs = await client.ReadDtcsAsync(0x12, Ct());

        Assert.Equal(
            new[]
            {
                new DtcRecord(0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed),
                new DtcRecord(0x801C20, DtcStatus.Confirmed),
            },
            dtcs);
        var sent = Assert.Single(transport.Sent);
        Assert.Equal(0x12, sent.Target);
        // Mask 0x0D = testFailed | pending | confirmed. A real F36 answered mask 0xFF with every code each unit
        // supports (status 0x40/0x50 "test not completed"), about 2,000 records; 0x0D gave its 53 real faults.
        Assert.Equal(new byte[] { 0x19, 0x02, 0x0D }, sent.Data.ToArray());
    }

    [Fact]
    public async Task ReadDtcs_NoRecords_ReturnsEmpty()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x59, 0x02, 0xFF));
        var client = new UdsClient(transport);

        var dtcs = await client.ReadDtcsAsync(0x12, Ct());

        Assert.Empty(dtcs);
    }

    [Fact]
    public async Task ReadDtcs_TruncatedRecord_ThrowsFormatException()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x59, 0x02, 0xFF, 0x12, 0xA4));
        var client = new UdsClient(transport);

        var ex = await Assert.ThrowsAsync<FormatException>(() => client.ReadDtcsAsync(0x12, Ct()));

        Assert.Equal("Control unit 0x12 sent a fault list in an unexpected format.", ex.Message);
    }

    [Fact]
    public async Task ReadDtcs_OnlySubFunctionByte_ThrowsFormatException()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x59, 0x02));
        var client = new UdsClient(transport);

        await Assert.ThrowsAsync<FormatException>(() => client.ReadDtcsAsync(0x12, Ct()));
    }

    [Fact]
    public async Task ReadDtcs_WrongSubFunctionEcho_IsSkippedAndTimesOut()
    {
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12, 0x59, 0x0A, 0xFF));
        var client = new UdsClient(transport) { P2 = TimeSpan.FromMilliseconds(100) };

        await Assert.ThrowsAsync<TimeoutException>(() => client.ReadDtcsAsync(0x12, Ct()));
    }

    [Fact]
    public async Task ReadDtcs_FirstResponseTimeoutOverride_TimesOutEarly()
    {
        var transport = new FakeTransport();
        var client = new UdsClient(transport) { P2 = TimeSpan.FromSeconds(2) };
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutException>(
            () => client.ReadDtcsAsync(0x12, TimeSpan.FromMilliseconds(150), Ct()));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Took {watch.Elapsed}.");
    }

    [Fact]
    public void DtcRecord_IsActiveAndCodeText()
    {
        var active = new DtcRecord(0x0012AB, DtcStatus.TestFailed);
        Assert.Equal("0012AB", active.CodeText);
        Assert.True(active.IsActive);

        Assert.False(new DtcRecord(0x0012AB, DtcStatus.Confirmed).IsActive);
    }

    [Fact]
    public async Task ReadDtcs_UnitIgnoresMask_RecordsWithoutFaultBitsAreDropped()
    {
        // One F36 unit (0x0D) sent status-0x00 records when asked with mask 0xFF; never trust the unit to filter.
        var transport = new FakeTransport();
        transport.OnNextRequest(Reply(0x12,
            0x59, 0x02, 0xFF,
            0x03, 0x03, 0x40, 0x50,   // test not completed since clear / this cycle: not a fault
            0x80, 0x40, 0x80, 0x0C,   // pending + confirmed: a fault
            0x03, 0x03, 0x41, 0x00,   // no status bits: not a fault
            0x03, 0x17, 0x82, 0x2F)); // failed now: a fault
        var client = new UdsClient(transport);

        var dtcs = await client.ReadDtcsAsync(0x12, Ct());

        Assert.Equal(new uint[] { 0x804080, 0x031782 }, dtcs.Select(d => d.Code));
    }
}
