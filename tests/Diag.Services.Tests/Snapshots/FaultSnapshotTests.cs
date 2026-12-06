using Diag.Protocols.Uds;
using Diag.Services.SessionLog;
using Diag.Services.Snapshots;
using Diag.Services.Storage;
using Diag.Services.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Tests.Snapshots;

public sealed class FaultSnapshotTests : IDisposable
{
    private const string FakeVin = "WBA00000000000001";
    private const string OtherVin = "WBA00000000000002";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-snapshot-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));

    private static readonly SavedFault Engine = new(0x12, 0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed);
    private static readonly SavedFault Body = new(0x40, 0x801C20, DtcStatus.Confirmed);
    private static readonly SavedFault Body2 = new(0x40, 0x030020, DtcStatus.Pending);

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private Task<CarStore> OpenAsync(string vin = FakeVin) =>
        CarStore.OpenAsync(CarStorePaths.FileFor(_dir, vin), vin, _time, Ct());

    [Fact]
    public async Task Save_ThenList_ReturnsFaultsAndTime()
    {
        await using var store = await OpenAsync();

        var id = await store.SaveAsync([Engine, Body], Ct());
        var list = await store.ListAsync(Ct());

        var snapshot = Assert.Single(list);
        Assert.Equal(id, snapshot.Id);
        Assert.Equal(_time.GetUtcNow(), snapshot.SavedAt);
        Assert.Equal([Engine, Body], snapshot.Faults);
    }

    [Fact]
    public async Task Delete_RemovesSnapshotAndItsItems()
    {
        var path = CarStorePaths.FileFor(_dir, FakeVin);
        long id;
        await using (var store = await OpenAsync())
        {
            id = await store.SaveAsync([Engine, Body], Ct());

            Assert.True(await store.DeleteAsync(id, Ct()));
            Assert.False(await store.DeleteAsync(id, Ct()));
            Assert.Empty(await store.ListAsync(Ct()));
        }

        await using var raw = new SqliteConnection($"Data Source={path};Pooling=False");
        await raw.OpenAsync(Ct());
        await using var command = raw.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM fault_snapshot_item";
        Assert.Equal(0L, await command.ExecuteScalarAsync(Ct()));
    }

    [Fact]
    public async Task DeleteAll_RemovesEverything()
    {
        await using var store = await OpenAsync();
        await store.SaveAsync([Engine], Ct());
        await store.SaveAsync([Body], Ct());

        Assert.Equal(2, await store.DeleteAllAsync(Ct()));
        Assert.Empty(await store.ListAsync(Ct()));
    }

    [Fact]
    public async Task DeleteOlderThan_RemovesOnlyOlderOnes()
    {
        await using var store = await OpenAsync();
        await store.SaveAsync([Engine], Ct());
        _time.Advance(TimeSpan.FromDays(40));
        var recent = await store.SaveAsync([Body], Ct());
        _time.Advance(TimeSpan.FromDays(5));

        var deleted = await store.DeleteOlderThanAsync(TimeSpan.FromDays(30), Ct());

        Assert.Equal(1, deleted);
        Assert.Equal(recent, Assert.Single(await store.ListAsync(Ct())).Id);
    }

    [Fact]
    public async Task Save_And_Delete_WriteAuditEntries_WithCountsButNoCodes()
    {
        await using var store = await OpenAsync();
        var id = await store.SaveAsync([Engine, Body, Body2], Ct());
        await store.DeleteAsync(id, Ct());

        var entries = (await store.ReadAllAsync(Ct())).Where(e => e.Step == LogStep.Snapshot).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Contains("2 units", entries[0].Detail);
        Assert.Contains("3 codes", entries[0].Detail);
        Assert.Contains("Deleted", entries[1].Detail);
        foreach (var entry in entries)
        {
            foreach (var code in new[] { Engine.Code, Body.Code, Body2.Code })
            {
                Assert.DoesNotContain(code.ToString("X6"), entry.Detail, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(code.ToString(), entry.Detail);
            }
        }
    }

    [Fact]
    public async Task Delete_OverwritesTheCodeInsideTheFile()
    {
        var path = CarStorePaths.FileFor(_dir, FakeVin);
        long id;
        await using (var store = await OpenAsync())
        {
            id = await store.SaveAsync([Engine], Ct());
        }

        // SQLite stores 0x12A4B1 as three big-endian bytes, so the code is visible in the file until it is deleted.
        byte[] code = [0x12, 0xA4, 0xB1];
        Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf(code) >= 0, "test set-up: the code should be in the file");

        await using (var store = await CarStore.OpenExistingAsync(path, _time, Ct()))
        {
            await store.DeleteAsync(id, Ct());
        }

        Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf(code) < 0, "the deleted code is still in the file");
    }

    [Fact]
    public async Task Retention_Off_DeletesNothing()
    {
        await using (var store = await OpenAsync())
        {
            await store.SaveAsync([Engine], Ct());
        }

        _time.Advance(TimeSpan.FromDays(400));

        Assert.Equal(0, await SnapshotRetention.ApplyAsync(_dir, _time, Ct()));
        await using var reopened = await OpenAsync();
        Assert.Single(await reopened.ListAsync(Ct()));
    }

    [Fact]
    public async Task Retention_On_DeletesOldSnapshotsInEveryCarFile()
    {
        foreach (var vin in new[] { FakeVin, OtherVin })
        {
            await using var store = await OpenAsync(vin);
            await store.SaveAsync([Engine], Ct());
        }

        _time.Advance(TimeSpan.FromDays(40));
        await using (var store = await OpenAsync())
        {
            await store.SaveAsync([Body], Ct());
        }

        new StoreSettings(30).Save(_dir);

        Assert.Equal(2, await SnapshotRetention.ApplyAsync(_dir, _time, Ct()));
        await using var first = await OpenAsync();
        await using var second = await OpenAsync(OtherVin);
        Assert.Equal([Body], Assert.Single(await first.ListAsync(Ct())).Faults);
        Assert.Empty(await second.ListAsync(Ct()));
    }
}
