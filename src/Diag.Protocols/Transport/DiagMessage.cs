namespace Diag.Protocols.Transport;

/// <summary>One diagnostic message between the tester and a control unit.</summary>
public readonly record struct DiagMessage(byte Source, byte Target, ReadOnlyMemory<byte> Data);
