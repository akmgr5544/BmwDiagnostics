using Diag.App.Theme;
using Diag.Services.Safety;

namespace Diag.App.Features.Settings;

public enum DistanceUnit
{
    Kilometres,
    Miles,
}

/// <summary>
/// The owner's choices for the app. The minimum battery voltages feed the safety gate; <see cref="AppSettingsStore"/> keeps
/// them between 11.0 and 14.5 V.
/// </summary>
public sealed record AppSettings(
    ThemeChoice Theme,
    DistanceUnit Units,
    bool ExpertMode,
    bool KeepSessionLog,
    bool HideVin,
    double MinVoltsClearFaults,
    double MinVoltsCbsReset)
{
    /// <summary>The lowest and highest minimum voltage the owner may set.</summary>
    public const double LowestAllowedVolts = 11.0;

    public const double HighestAllowedVolts = 14.5;

    public static AppSettings Defaults { get; } = new(ThemeChoice.System, DistanceUnit.Kilometres, false, true, true, 12.0, 12.2);

    public SafetyLimits ToSafetyLimits() => new(MinVoltsClearFaults, MinVoltsCbsReset);
}
