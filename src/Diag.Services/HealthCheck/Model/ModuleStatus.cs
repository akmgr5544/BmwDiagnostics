namespace Diag.Services.HealthCheck.Model;

/// <summary>What happened when one control unit's fault list was read.</summary>
public enum ModuleStatus
{
    /// <summary>Answered with an empty fault list.</summary>
    Ok,

    /// <summary>Answered with one or more fault codes.</summary>
    HasFaults,

    /// <summary>Never answered in time.</summary>
    NoReply,

    /// <summary>The gateway says there is no control unit at this address.</summary>
    NotPresent,

    /// <summary>Answered, but refused the request or sent a list we could not read.</summary>
    CouldNotRead,
}
