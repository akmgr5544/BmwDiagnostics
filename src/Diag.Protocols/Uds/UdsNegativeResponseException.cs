namespace Diag.Protocols.Uds;

/// <summary>A control unit refused a request (UDS negative response <c>7F sid nrc</c>).</summary>
public class UdsNegativeResponseException(byte serviceId, byte responseCode)
    : Exception($"Control unit refused service 0x{serviceId:X2}: {Describe(responseCode)} (0x{responseCode:X2}).")
{
    public byte ServiceId { get; } = serviceId;

    public byte ResponseCode { get; } = responseCode;

    public static string Describe(byte responseCode) => responseCode switch
    {
        0x11 => "service not supported",
        0x12 => "sub-function not supported",
        0x13 => "incorrect message length or format",
        0x21 => "busy, try again",
        0x22 => "conditions not correct",
        0x31 => "request out of range",
        0x33 => "security access denied",
        0x7F => "service not supported in the active session",
        _ => "refused",
    };
}
