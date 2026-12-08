using Diag.Services.HealthCheck.Model;
using Diag.Services.Storage;
using Diag.Services.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Diag.Services.Tests.Storage;

public sealed class LastCheckTests : IDisposable
{
    private const string FakeVin = "WBA00000000000001";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-lastcheck-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    private string Path_() => CarStorePaths.FileFor(_dir, FakeVin);

    private Task<CarStore> OpenAsync() => CarStore.OpenAsync(Path_(), FakeVin, _time, Ct());

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task ReadLastCheck_NothingSaved_ReturnsNull()
    {
        await using var store = await OpenAsync();

        Assert.Null(await store.ReadLastCheckAsync(Ct()));
    }

    [Fact]
    public async Task SaveThenRead_RoundTripsAllFields()
    {
        await using var store = await OpenAsync();
        var check = new LastCheck(_time.GetUtcNow().AddDays(-12), Units: 23, Faults: 58, Verdict.CheckSoon);

        await store.SaveLastCheckAsync(check, Ct());

        Assert.Equal(check, await store.ReadLastCheckAsync(Ct()));
    }

    [Fact]
    public async Task Save_Twice_KeepsOnlyTheNewest()
    {
        await using var store = await OpenAsync();
        await store.SaveLastCheckAsync(new LastCheck(_time.GetUtcNow(), 4, 2, Verdict.CheckSoon), Ct());
        var newer = new LastCheck(_time.GetUtcNow().AddHours(1), 5, 0, Verdict.AllClear);

        await store.SaveLastCheckAsync(newer, Ct());

        Assert.Equal(newer, await store.ReadLastCheckAsync(Ct()));
    }

    [Fact]
    public async Task LastCheck_SurvivesReopeningTheFile()
    {
        var check = new LastCheck(_time.GetUtcNow(), 4, 2, Verdict.Incomplete);
        await using (var store = await OpenAsync())
        {
            await store.SaveLastCheckAsync(check, Ct());
        }

        await using var reopened = await OpenAsync();

        Assert.Equal(check, await reopened.ReadLastCheckAsync(Ct()));
    }

    [Fact]
    public async Task OldCarFileWithoutTheTable_StillOpens()
    {
        await using (await OpenAsync())
        {
        }

        // A car file written before this table existed.
        await using (var raw = new SqliteConnection($"Data Source={Path_()};Pooling=False"))
        {
            await raw.OpenAsync(Ct());
            await using var drop = raw.CreateCommand();
            drop.CommandText = "DROP TABLE last_check";
            await drop.ExecuteNonQueryAsync(Ct());
        }

        await using var reopened = await OpenAsync();

        Assert.Null(await reopened.ReadLastCheckAsync(Ct()));
        await reopened.SaveLastCheckAsync(new LastCheck(_time.GetUtcNow(), 1, 0, Verdict.AllClear), Ct());
        Assert.NotNull(await reopened.ReadLastCheckAsync(Ct()));
    }
}
