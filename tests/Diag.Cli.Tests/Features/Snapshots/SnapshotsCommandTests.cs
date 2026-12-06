using System.Text.RegularExpressions;
using Diag.Cli.Tests.Support;
using Diag.Protocols.Uds;
using Diag.Services.Snapshots;
using Diag.Services.Storage;
using static Diag.Cli.Tests.Support.CliRunner;

namespace Diag.Cli.Tests.Features.Snapshots;

public sealed class SnapshotsCommandTests : IDisposable
{
    private const string Vin = "WBA00000000000001";
    private const string OtherVin = "WBA00000000000002";
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly SavedFault Engine = new(0x12, 0x12A4B1, DtcStatus.TestFailed | DtcStatus.Confirmed);
    private static readonly SavedFault Body = new(0x40, 0x801C20, DtcStatus.Confirmed);
    private static readonly SavedFault Body2 = new(0x40, 0x030020, DtcStatus.Pending);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-cli-snapshot-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

    private Task<(int Exit, string Out, string Err)> SnapshotsAsync(string input, params string[] args) =>
        RunWithInput(input, ["snapshots", .. args, "--data-dir", _dir]);

    private async Task SeedAsync(string vin, DateTimeOffset at, params SavedFault[] faults)
    {
        await using var store = await CarStore.OpenAsync(CarStorePaths.FileFor(_dir, vin), vin, new FixedTime(at), Ct());
        await store.SaveAsync(faults, Ct());
    }

    private static string KeyOf(string dataDir, string vin) =>
        Path.GetFileNameWithoutExtension(CarStorePaths.FileFor(dataDir, vin))[..8];

    [Fact]
    public async Task List_ShowsMaskedVin_AndCounts_NeverTheFullVin()
    {
        await SeedAsync(Vin, LongAgo, Engine, Body, Body2);

        var (exit, output, error) = await SnapshotsAsync("", "list");

        Assert.True(exit == 0, error);
        Assert.Contains($"{KeyOf(_dir, Vin)}-1", output);
        Assert.Contains("2020-01-01 12:00 UTC", output);
        Assert.Contains("WBA…0001", output);
        Assert.Contains("2 units, 3 codes", output);
        Assert.DoesNotContain(Vin, output);
        Assert.DoesNotContain("12A4B1", output);
    }

    [Fact]
    public async Task List_Empty_SaysSo()
    {
        var (exit, output, _) = await SnapshotsAsync("", "list");

        Assert.Equal(0, exit);
        Assert.Contains("No saved fault lists.", output);
    }

    [Fact]
    public async Task Delete_ById_AfterConfirmation_RemovesIt()
    {
        await SeedAsync(Vin, LongAgo, Engine);
        var id = $"{KeyOf(_dir, Vin)}-1";

        var (exit, output, _) = await SnapshotsAsync("y\n", "delete", id);

        Assert.Equal(0, exit);
        Assert.Contains($"Delete saved fault list {id} permanently? [y/N]", output);
        Assert.Contains($"Deleted saved fault list {id}.", output);
        Assert.Contains("No saved fault lists.", (await SnapshotsAsync("", "list")).Out);
    }

    [Fact]
    public async Task Delete_Declined_KeepsIt()
    {
        await SeedAsync(Vin, LongAgo, Engine);

        var (exit, output, _) = await SnapshotsAsync("n\n", "delete", $"{KeyOf(_dir, Vin)}-1");

        Assert.Equal(5, exit);
        Assert.Contains("Nothing was deleted.", output);
        Assert.DoesNotContain("No saved fault lists.", (await SnapshotsAsync("", "list")).Out);
    }

    [Fact]
    public async Task DeleteAll_RemovesEveryList_InEveryCarFile()
    {
        await SeedAsync(Vin, LongAgo, Engine);
        await SeedAsync(OtherVin, LongAgo, Body);

        var (exit, output, _) = await SnapshotsAsync("y\n", "delete", "--all");

        Assert.Equal(0, exit);
        Assert.Contains("Delete all 2 saved fault lists permanently? [y/N]", output);
        Assert.Contains("Deleted 2 saved fault lists.", output);
        Assert.Contains("No saved fault lists.", (await SnapshotsAsync("", "list")).Out);
    }

    [Fact]
    public async Task Delete_UnknownId_ErrorAndExit2()
    {
        await SeedAsync(Vin, LongAgo, Engine);

        var (exit, _, error) = await SnapshotsAsync("y\n", "delete", "deadbeef-9");

        Assert.Equal(2, exit);
        Assert.Contains("There is no saved fault list with the id deadbeef-9.", error);
    }

    [Fact]
    public async Task Delete_NoIdAndNoAll_IsAUsageError()
    {
        var (exit, _, error) = await SnapshotsAsync("", "delete");

        Assert.Equal(1, exit);
        Assert.Contains("Give a list id, or --all.", error);
    }

    [Fact]
    public async Task Retention_Set_SavedAndPrinted()
    {
        var (exit, output, _) = await SnapshotsAsync("", "retention", "90");
        Assert.Equal(0, exit);
        Assert.Contains("Saved fault lists older than 90 days will be deleted automatically.", output);
        Assert.Equal(90, StoreSettings.Load(_dir).SnapshotRetentionDays);

        var off = await SnapshotsAsync("", "retention", "off");
        Assert.Contains("Automatic deletion is off.", off.Out);
        Assert.Null(StoreSettings.Load(_dir).SnapshotRetentionDays);
    }

    [Theory]
    [InlineData("banana")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("3651")]
    [InlineData("1000000")]
    [InlineData("99999999999")]
    public async Task Retention_NotAPositiveNumber_IsAUsageError(string value)
    {
        var (exit, _, error) = await SnapshotsAsync("", "retention", value);

        Assert.Equal(1, exit);
        Assert.Contains("Give a number of days from 1 to 3650, or 'off'.", error);
        Assert.Null(StoreSettings.Load(_dir).SnapshotRetentionDays);
    }

    [Fact]
    public async Task Retention_AbsurdValueInTheSettingsFile_MeansOff_AndNothingCrashes()
    {
        // A hand-edited settings file must not turn every later command into a crash.
        await SeedAsync(Vin, LongAgo, Engine);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ \"snapshotRetentionDays\": 1000000 }");

        var (exit, output, error) = await SnapshotsAsync("", "list");

        Assert.True(exit == 0, error);
        Assert.DoesNotContain("retention period", output);
        Assert.Contains("1 units, 1 codes", output);
    }

    [Fact]
    public async Task Retention_Applied_OnNextCommand_DeletesOldLists()
    {
        await SeedAsync(Vin, LongAgo, Engine);
        await SnapshotsAsync("", "retention", "30");

        var (exit, output, _) = await SnapshotsAsync("", "list");

        Assert.Equal(0, exit);
        Assert.Contains("Deleted 1 saved fault list older than the retention period.", output);
        Assert.Contains("No saved fault lists.", output);
    }

    [Fact]
    public async Task Retention_Off_DeletesNothing()
    {
        await SeedAsync(Vin, LongAgo, Engine);

        var (_, output, _) = await SnapshotsAsync("", "list");

        Assert.DoesNotContain("retention period", output);
        Assert.Matches(new Regex(@"[0-9a-f]{8}-1 "), output);
    }

    [Fact]
    public async Task Clear_AppliesRetention_ToOtherCarsOldLists()
    {
        await SeedAsync(OtherVin, LongAgo, Body);
        await SnapshotsAsync("", "retention", "30");

        var (exit, output, error) = await RunWithInput("y\n", "clear", "--sim", "--data-dir", _dir);

        Assert.True(exit == 0, error);
        Assert.Contains("Deleted 1 saved fault list older than the retention period.", output);
        var left = (await SnapshotsAsync("", "list")).Out;
        Assert.DoesNotContain("2020-01-01", left);
        Assert.Contains("2 units, 2 codes", left); // the list the clear just saved
    }
}
