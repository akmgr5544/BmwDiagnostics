using Diag.Knowledge.Loading;
using Diag.Knowledge.Model;

namespace Diag.Knowledge.Tests.Packs;

/// <summary>The packs shipped in <c>knowledge/</c>, copied to the test output as <c>knowledge/**</c>.</summary>
public class ShippedPackTests
{
    private const string MadeUp = "made-up demo data, not real";

    private static KnowledgePack LoadShipped(string id) =>
        KnowledgePackLoader.Load(Path.Combine(AppContext.BaseDirectory, "knowledge", id));

    [Fact]
    public void FgSeries_LoadsWithoutProblems_IsNotDemo()
    {
        var pack = LoadShipped("fg-series");

        Assert.Equal("fg-series", pack.Id);
        Assert.Equal("0.1.0", pack.Version);
        Assert.False(pack.IsDemo);
        Assert.Equal(0, pack.FaultCount);

        var gateway = Assert.Single(pack.Modules);
        Assert.Equal(0x10, gateway.Address);
        Assert.Equal("Gateway", gateway.Name.Get("en"));
        Assert.False(gateway.Optional);
        Assert.Contains(gateway.Sources, s => s.Contains("quantexlab.com", StringComparison.Ordinal));
        Assert.Contains(gateway.Sources, s => s.Contains("scapy.readthedocs.io", StringComparison.Ordinal));
    }

    [Fact]
    public void Demo_LoadsWithoutProblems_IsDemo_HasTwoFaults()
    {
        var pack = LoadShipped("demo");

        Assert.Equal("demo", pack.Id);
        Assert.True(pack.IsDemo);
        Assert.Equal("Demo car (made-up data)", pack.Title.Get("en"));
        Assert.Equal(new byte[] { 0x10, 0x12, 0x40, 0x63 }, pack.Modules.Select(m => m.Address));
        Assert.True(pack.FindModule(0x63)!.Optional);
        Assert.Equal("Rear-seat entertainment", pack.FindModule(0x63)!.Name.Get("en"));
        Assert.Equal(2, pack.FaultCount);

        var engine = pack.FindFault(0x12, 0x12A4B1)!;
        Assert.Equal(Severity.Soon, engine.Severity);
        Assert.Equal("Exhaust gas sensor reading too low", engine.Title.Get("en"));
        Assert.NotNull(engine.Meaning);
        Assert.NotNull(engine.Seriousness);
        Assert.NotNull(engine.Advice);
        Assert.Equal(3, engine.Causes.Count);

        var body = pack.FindFault(0x40, 0x801C20)!;
        Assert.Equal(Severity.Info, body.Severity);
        Assert.Equal("Voltage dipped during engine start", body.Title.Get("en"));
    }

    [Fact]
    public void Demo_EverySource_SaysMadeUp()
    {
        var pack = LoadShipped("demo");
        var faults = pack.Modules
            .SelectMany(m => new uint[] { 0x12A4B1, 0x801C20 }.Select(c => pack.FindFault(m.Address, c)))
            .OfType<FaultInfo>()
            .ToList();

        Assert.Equal(2, faults.Count);
        Assert.All(pack.Modules, m => Assert.Equal([MadeUp], m.Sources));
        Assert.All(faults, f => Assert.Equal([MadeUp], f.Sources));
    }
}
