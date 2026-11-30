namespace Diag.Knowledge.Model;

/// <summary>How serious a fault is, in increasing order. <see cref="Unknown"/> is the default and is never guessed away.</summary>
public enum Severity
{
    Unknown,
    Info,
    Soon,
    Stop,
}
