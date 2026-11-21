namespace Diag.Protocols.Hsfz;

/// <summary>A connection-level problem reported by, or detected on, an HSFZ session.</summary>
public class HsfzException(string message, HsfzControlWord? control = null) : Exception(message)
{
    public HsfzControlWord? Control { get; } = control;
}
