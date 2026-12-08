using System.Net;
using Diag.App.Features.Connect;
using Diag.App.Session;
using Diag.Protocols.Hsfz;

namespace Diag.App.Tests.Support;

internal sealed class FakeCarFinder : ICarFinder
{
    public IReadOnlyList<VehicleAnnouncement> Cars { get; set; } = [];

    public Exception? Throws { get; set; }

    /// <summary>When set, a search waits here until the test completes it (or cancels).</summary>
    public TaskCompletionSource? Gate { get; set; }

    public int Calls { get; private set; }

    public async Task<IReadOnlyList<VehicleAnnouncement>> FindAsync(TimeSpan timeout, CancellationToken ct)
    {
        Calls++;
        if (Gate is not null)
        {
            await Gate.Task.WaitAsync(ct);
        }

        return Throws is not null ? throw Throws : Cars;
    }
}

internal sealed class FakeAdapterDetector(string? name) : IAdapterDetector
{
    public string? DetectAdapterName() => name;
}

/// <summary>An opener that hands out a pre-made demo session (or fails, or waits) so view model tests need no car.</summary>
internal sealed class FakeSessionOpener(ISessionOpener realDemoOpener) : ISessionOpener
{
    public Exception? RealThrows { get; set; }

    public TaskCompletionSource? RealGate { get; set; }

    public int RealCalls { get; private set; }

    public int DemoCalls { get; private set; }

    public async Task<AppSession> OpenRealAsync(VehicleAnnouncement car, CancellationToken ct)
    {
        RealCalls++;
        if (RealGate is not null)
        {
            await RealGate.Task.WaitAsync(ct);
        }

        return RealThrows is not null ? throw RealThrows : await realDemoOpener.OpenDemoAsync(ct);
    }

    public Task<AppSession> OpenDemoAsync(CancellationToken ct)
    {
        DemoCalls++;
        return realDemoOpener.OpenDemoAsync(ct);
    }
}

internal static class Announcements
{
    public static VehicleAnnouncement Car(string vin = "WBA00000000000001", string address = "169.254.12.7") =>
        new(vin, 0x10, MacAddress: null, IPAddress.Parse(address));
}
