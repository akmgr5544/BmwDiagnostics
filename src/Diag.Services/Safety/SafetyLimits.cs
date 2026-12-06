namespace Diag.Services.Safety;

/// <summary>Minimum battery voltages (MVP spec §6a). Conservative defaults; the app lets Expert mode change them.</summary>
public sealed record SafetyLimits(double ClearFaultsMinVolts = 12.0, double CbsResetMinVolts = 12.2);
