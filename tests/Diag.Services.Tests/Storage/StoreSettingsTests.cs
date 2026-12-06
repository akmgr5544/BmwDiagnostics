
using Diag.Services.Storage;

namespace Diag.Services.Tests.Storage;

public sealed class StoreSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-settings-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void LargestAllowedValue_IsKept()
    {
        new StoreSettings(StoreSettings.MaxRetentionDays).Save(_dir);

        Assert.Equal(3650, StoreSettings.Load(_dir).SnapshotRetentionDays);
    }

    [Fact]
    public void RoundTrips()
    {
        new StoreSettings(90).Save(_dir);

        Assert.Equal(90, StoreSettings.Load(_dir).SnapshotRetentionDays);
    }

    [Fact]
    public void Off_RoundTripsAsNull()
    {
        StoreSettings.Off.Save(_dir);

        Assert.Null(StoreSettings.Load(_dir).SnapshotRetentionDays);
    }

    [Fact]
    public void MissingFile_MeansOff() => Assert.Null(StoreSettings.Load(_dir).SnapshotRetentionDays);

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{ \"snapshotRetentionDays\": -5 }")]
    [InlineData("{ \"snapshotRetentionDays\": 0 }")]
    [InlineData("{ \"snapshotRetentionDays\": 3651 }")]
    [InlineData("{ \"snapshotRetentionDays\": 99999999 }")]
    public void CorruptOrNonsenseFile_MeansOff(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), content);

        Assert.Null(StoreSettings.Load(_dir).SnapshotRetentionDays);
    }
}
