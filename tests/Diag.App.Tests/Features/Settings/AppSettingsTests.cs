using Diag.App.Features.Settings;
using Diag.App.Theme;

namespace Diag.App.Tests.Features.Settings;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "diag-appsettings-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private void WriteFile(string content)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "app-settings.json"), content);
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults() => Assert.Equal(AppSettings.Defaults, AppSettingsStore.Load(_dir));

    [Fact]
    public void Defaults_AreTheSpecValues()
    {
        var d = AppSettings.Defaults;

        Assert.Equal(new AppSettings(ThemeChoice.System, DistanceUnit.Kilometres, false, true, true, 12.0, 12.2), d);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var settings = new AppSettings(ThemeChoice.Dark, DistanceUnit.Miles, true, false, false, 12.4, 12.8);

        AppSettingsStore.Save(settings, _dir);

        Assert.Equal(settings, AppSettingsStore.Load(_dir));
    }

    [Fact]
    public void Save_CreatesTheFolder()
    {
        AppSettingsStore.Save(AppSettings.Defaults, Path.Combine(_dir, "deeper", "still"));

        Assert.True(File.Exists(Path.Combine(_dir, "deeper", "still", "app-settings.json")));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    public void Load_NotAUsableJsonObject_ReturnsDefaults(string content)
    {
        WriteFile(content);

        Assert.Equal(AppSettings.Defaults, AppSettingsStore.Load(_dir));
    }

    [Theory]
    [InlineData("11.0", 11.0)]
    [InlineData("14.5", 14.5)]
    [InlineData("10.9", 12.0)]
    [InlineData("14.6", 12.0)]
    [InlineData("-1", 12.0)]
    [InlineData("\"twelve\"", 12.0)]
    [InlineData("null", 12.0)]
    public void Load_VoltageOutsideRange_ReplacesOnlyThatField(string value, double expectedClearVolts)
    {
        WriteFile($"{{ \"theme\": \"Dark\", \"minVoltsClearFaults\": {value} }}");

        var loaded = AppSettingsStore.Load(_dir);

        Assert.Equal(expectedClearVolts, loaded.MinVoltsClearFaults);
        Assert.Equal(ThemeChoice.Dark, loaded.Theme); // the rest of the file is kept
        Assert.Equal(12.2, loaded.MinVoltsCbsReset);
    }

    [Fact]
    public void Load_UnknownThemeName_BecomesSystem_AndOtherFieldsSurvive()
    {
        WriteFile("{ \"theme\": \"Sepia\", \"units\": \"Miles\", \"expertMode\": true }");

        var loaded = AppSettingsStore.Load(_dir);

        Assert.Equal(ThemeChoice.System, loaded.Theme);
        Assert.Equal(DistanceUnit.Miles, loaded.Units);
        Assert.True(loaded.ExpertMode);
    }

    [Fact]
    public void Load_WrongTypeForABoolean_UsesTheDefaultForThatField()
    {
        WriteFile("{ \"hideVin\": \"yes\", \"keepSessionLog\": false }");

        var loaded = AppSettingsStore.Load(_dir);

        Assert.True(loaded.HideVin); // default
        Assert.False(loaded.KeepSessionLog); // the valid field survives
    }

    [Fact]
    public void Load_ExtraUnknownFields_AreIgnored()
    {
        WriteFile("{ \"theme\": \"Light\", \"somethingFromTheFuture\": { \"a\": 1 } }");

        Assert.Equal(ThemeChoice.Light, AppSettingsStore.Load(_dir).Theme);
    }

    [Fact]
    public void ToSafetyLimits_UsesTheTwoVoltages()
    {
        var limits = new AppSettings(ThemeChoice.System, DistanceUnit.Kilometres, false, true, true, 12.4, 12.8).ToSafetyLimits();

        Assert.Equal(12.4, limits.ClearFaultsMinVolts);
        Assert.Equal(12.8, limits.CbsResetMinVolts);
    }
}
