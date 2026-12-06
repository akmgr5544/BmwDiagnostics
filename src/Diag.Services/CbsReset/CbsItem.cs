namespace Diag.Services.CbsReset;

/// <summary>One service-reminder (CBS) item and how much is left until it is due.</summary>
public sealed record CbsItem(string Name, int RemainingKm, int RemainingDays);
