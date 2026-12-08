using Diag.Protocols.Hsfz;
using Diag.Protocols.Uds;

namespace Diag.Services.Connection;

public static class CommunicationErrors
{
    /// <summary>Errors that end a command with exit code 3 and a plain message (no stack trace).</summary>
    public static bool IsCommunicationError(Exception ex) =>
        ex is HsfzException or UdsNegativeResponseException or TimeoutException or FormatException;
}
