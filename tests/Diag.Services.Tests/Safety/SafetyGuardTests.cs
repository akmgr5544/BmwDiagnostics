
using Diag.Services.Providers;
using Diag.Services.Safety;

namespace Diag.Services.Tests.Safety;

public class SafetyGuardTests
{
    private static CancellationToken Ct() => new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;

    private sealed class Readings(double? volts, IgnitionState ignition) : IBatteryVoltageSource, IIgnitionStateSource
    {
        public ValueTask<double?> ReadVoltsAsync(CancellationToken ct) => ValueTask.FromResult(volts);

        ValueTask<IgnitionState> IIgnitionStateSource.ReadAsync(CancellationToken ct) => ValueTask.FromResult(ignition);
    }

    private static Task<GuardResult> EvaluateAsync(double? volts, IgnitionState ignition, double minVolts = 12.0)
    {
        var readings = new Readings(volts, ignition);
        return new SafetyGuard(readings, readings).EvaluateAsync(minVolts, Ct());
    }

    [Fact]
    public async Task Voltage_ExactlyAtMinimum_Passes()
    {
        var result = await EvaluateAsync(12.0, IgnitionState.OnEngineOff, minVolts: 12.0);

        Assert.False(result.IsRefused);
        Assert.Empty(result.FactsToConfirm);
    }

    [Fact]
    public async Task Voltage_JustBelow_IsRefused_WithExactText()
    {
        var result = await EvaluateAsync(11.9, IgnitionState.OnEngineOff, minVolts: 12.0);

        Assert.True(result.IsRefused);
        Assert.Equal(
            ["Battery voltage is 11.9 V; at least 12.0 V is needed. Connect a battery charger and try again."],
            result.Refusals);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public async Task Voltage_NaNInfinityZeroNegative_AreTreatedAsUnreadable(double volts)
    {
        var result = await EvaluateAsync(volts, IgnitionState.OnEngineOff);

        Assert.False(result.IsRefused);
        var fact = Assert.Single(result.FactsToConfirm);
        Assert.Equal(new OwnerFact("charger", "Can't read the battery voltage. Is a battery charger connected?"), fact);
    }

    [Fact]
    public async Task Voltage_Unreadable_AsksTheOwner_NeverAssumesFine()
    {
        var result = await EvaluateAsync(null, IgnitionState.OnEngineOff);

        Assert.Equal("charger", Assert.Single(result.FactsToConfirm).Key);
        Assert.DoesNotContain(result.Measured, m => m.StartsWith("Battery", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ignition_EngineRunning_IsRefused()
    {
        var result = await EvaluateAsync(12.6, IgnitionState.EngineRunning);

        Assert.Equal(
            ["The engine is running. Switch the engine off, keep the ignition on, and try again."],
            result.Refusals);
    }

    [Fact]
    public async Task Ignition_Off_IsRefused()
    {
        var result = await EvaluateAsync(12.6, IgnitionState.Off);

        Assert.Equal(
            ["The ignition is off. Switch the ignition on (engine off) and try again."],
            result.Refusals);
    }

    [Fact]
    public async Task Ignition_Unknown_AsksTheOwner()
    {
        var result = await EvaluateAsync(12.6, IgnitionState.Unknown);

        Assert.False(result.IsRefused);
        Assert.Equal(
            new OwnerFact("ignition", "Can't tell the ignition state. Is the ignition on with the engine off?"),
            Assert.Single(result.FactsToConfirm));
    }

    [Fact]
    public async Task LowVoltageAndEngineRunning_BothAreReported()
    {
        var result = await EvaluateAsync(11.0, IgnitionState.EngineRunning);

        Assert.Equal(2, result.Refusals.Count);
    }

    [Fact]
    public async Task AllGood_NoRefusalsNoFacts_RecordsWhatWasMeasured()
    {
        var result = await EvaluateAsync(12.6, IgnitionState.OnEngineOff);

        Assert.False(result.IsRefused);
        Assert.Empty(result.FactsToConfirm);
        Assert.Equal(["Battery 12.6 V", "Ignition on, engine off"], result.Measured);
    }

    [Fact]
    public async Task UnavailableReadings_ReturnsNullAndUnknown()
    {
        var readings = new UnavailableReadings();

        Assert.Null(await readings.ReadVoltsAsync(Ct()));
        Assert.Equal(IgnitionState.Unknown, await ((IIgnitionStateSource)readings).ReadAsync(Ct()));
    }

    [Fact]
    public void Limits_DefaultToTheSpecThresholds()
    {
        var limits = new SafetyLimits();

        Assert.Equal(12.0, limits.ClearFaultsMinVolts);
        Assert.Equal(12.2, limits.CbsResetMinVolts);
    }
}
