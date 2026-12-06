namespace Diag.Services.Providers;

/// <summary>What the car says about its ignition and engine. <see cref="Unknown"/> means it couldn't be read.</summary>
public enum IgnitionState
{
    Unknown,
    Off,
    OnEngineOff,
    EngineRunning,
}
