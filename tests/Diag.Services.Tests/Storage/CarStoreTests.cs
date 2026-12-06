using Diag.Services.SessionLog;
using Diag.Services.Storage;
using Diag.Services.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Tests.Storage;

public sealed class CarStoreTests : IDisposable
{
    private const string FakeVin = "WBA00000000000001";
    private const string OtherVin = "WBA00000000000002";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-store-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    private string PathFor(string vin) => CarStorePaths.FileFor(_dir, vin);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void FileFor_SameVin_SameFile() =>
        Assert.Equal(CarStorePaths.FileFor(_dir, FakeVin), CarStorePaths.FileFor(_dir, FakeVin.ToLowerInvariant()));

    [Fact]
    public void FileFor_DifferentVins_DifferentFiles() =>
        Assert.NotEqual(CarStorePaths.FileFor(_dir, FakeVin), CarStorePaths.FileFor(_dir, OtherVin));

    [Fact]
    public void FileFor_NameDoesNotContainTheVin()
    {
        var path = CarStorePaths.FileFor(_dir, FakeVin);

        Assert.DoesNotContain(FakeVin, path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Path.Combine(_dir, "cars"), Path.GetDirectoryName(path));
        Assert.Equal(".sqlite", Path.GetExtension(path));
        Assert.Equal(32, Path.GetFileNameWithoutExtension(path).Length);
    }

    [Fact]
    public async Task Append_ThenReadAll_ReturnsEntriesInOrder()
    {
        await using var store = await CarStore.OpenAsync(PathFor(FakeVin), FakeVin, _time, Ct());
        var first = new LogEntry(_time.GetUtcNow(), "clear-faults", LogStep.PreCheck, null, "Battery 12.6 V");
        var second = new LogEntry(_time.GetUtcNow().AddSeconds(2), "clear-faults", LogStep.Action, 0x12, "Clear accepted");

        await store.AppendAsync(first, Ct());
        await store.AppendAsync(second, Ct());

        Assert.Equal([first, second], await store.ReadAllAsync(Ct()));
    }

    [Fact]
    public async Task AuditLog_UpdateAndDelete_AreRejectedByTheDatabase()
    {
        var path = PathFor(FakeVin);
        await using (var store = await CarStore.OpenAsync(path, FakeVin, _time, Ct()))
        {
            await store.AppendAsync(new LogEntry(_time.GetUtcNow(), "a", LogStep.Result, null, "done"), Ct());
        }

        await using var raw = new SqliteConnection($"Data Source={path};Pooling=False");
        await raw.OpenAsync(Ct());
        foreach (var sql in new[] { "UPDATE audit_log SET detail = 'changed'", "DELETE FROM audit_log" })
        {
            await using var command = raw.CreateCommand();
            command.CommandText = sql;
            await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync(Ct()));
        }
    }

    [Fact]
    public async Task Open_FileOfAnotherCar_Throws()
    {
        var path = PathFor(FakeVin);
        await using (await CarStore.OpenAsync(path, FakeVin, _time, Ct()))
        {
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => CarStore.OpenAsync(path, OtherVin, _time, Ct()));
    }

    [Fact]
    public async Task OpenExisting_ReadsTheVinAndKeepsEarlierEntries()
    {
        var path = PathFor(FakeVin);
        await using (var store = await CarStore.OpenAsync(path, FakeVin, _time, Ct()))
        {
            await store.AppendAsync(new LogEntry(_time.GetUtcNow(), "a", LogStep.Result, null, "done"), Ct());
        }

        await using var reopened = await CarStore.OpenExistingAsync(path, _time, Ct());

        Assert.Equal(FakeVin, reopened.Vin);
        Assert.Equal(Path.GetFileNameWithoutExtension(path)[..8], reopened.FileKey);
        Assert.Single(await reopened.ReadAllAsync(Ct()));
    }
}
