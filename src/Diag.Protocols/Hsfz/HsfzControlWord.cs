namespace Diag.Protocols.Hsfz;

/// <summary>HSFZ (BMW high-speed vehicle access over Ethernet) control words.</summary>
public enum HsfzControlWord : ushort
{
    Diagnostic = 0x0001,
    Ack = 0x0002,
    VehicleIdentRequest = 0x0011,
    AliveCheck = 0x0012,
    IncorrectTesterAddress = 0x0040,
    IncorrectControlWord = 0x0041,
    IncorrectFormat = 0x0042,
    IncorrectDestinationAddress = 0x0043,
    MessageTooLarge = 0x0044,
    DiagnosticAppNotReady = 0x0045,
}
