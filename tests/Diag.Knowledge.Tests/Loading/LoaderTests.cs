using Diag.Knowledge.Exceptions;
using Diag.Knowledge.Loading;
using Diag.Knowledge.Model;
using static Diag.Knowledge.Tests.Support.TestPacks;

namespace Diag.Knowledge.Tests.Loading;

public class LoaderTests
{
    [Fact]
    public void Load_MinimalPack_ReadsIdVersionTitleAndDemoFlag()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules));

        Assert.Equal("test-pack", pack.Id);
        Assert.Equal("0.1.0", pack.Version);
        Assert.Equal("Test pack", pack.Title.Get("en"));
        Assert.False(pack.IsDemo);
    }

    [Fact]
    public void Load_DemoTrue_SetsIsDemo()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack.Replace("demo: false", "demo: true"), MinimalModules));

        Assert.True(pack.IsDemo);
    }

    [Fact]
    public void Load_Modules_SortedByAddress_WithOptionalDefaultFalse()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules));

        Assert.Equal(new byte[] { 0x12, 0x40, 0x63 }, pack.Modules.Select(m => m.Address));
        Assert.False(pack.FindModule(0x40)!.Optional);
        Assert.True(pack.FindModule(0x63)!.Optional);
        Assert.Equal("Motorsteuergerät", pack.FindModule(0x12)!.Name.Get("de"));
        Assert.Equal(["test fixture"], pack.FindModule(0x12)!.Sources);
    }

    [Fact]
    public void Load_FaultEntry_AllFieldsMapped()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults)));

        Assert.Equal(1, pack.FaultCount);
        var fault = pack.FindFault(0x12, 0x12A4B1);
        Assert.NotNull(fault);
        Assert.Equal(0x12, fault.Module);
        Assert.Equal(0x12A4B1u, fault.Code);
        Assert.Equal(Severity.Soon, fault.Severity);
        Assert.Equal("Exhaust gas sensor reading too low", fault.Title.Get("en"));
        Assert.Equal("The sensor reports less than expected.", fault.Meaning!.Get("en"));
        Assert.Equal("Safe to drive for now, but fuel use may rise.", fault.Seriousness!.Get("en"));
        Assert.Equal(["Damaged sensor wiring", "Worn sensor"], fault.Causes.Select(c => c.Get("en")));
        Assert.Equal("Have the sensor and its wiring checked.", fault.Advice!.Get("en"));
        Assert.Equal(["test fixture A", "test fixture B"], fault.Sources);
    }

    [Fact]
    public void Load_OptionalFaultFieldsMissing_AreNullOrEmpty()
    {
        const string faults = """
            module: "0x40"
            faults:
              - code: "0x801C20"
                severity: info
                title: { en: "Information only" }
                sources: ["test fixture"]
            """;

        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules, ("0x40.yaml", faults)));

        var fault = pack.FindFault(0x40, 0x801C20)!;
        Assert.Equal(Severity.Info, fault.Severity);
        Assert.Null(fault.Meaning);
        Assert.Null(fault.Seriousness);
        Assert.Null(fault.Advice);
        Assert.Empty(fault.Causes);
    }

    [Fact]
    public void Load_NoFaultsDirectory_IsValid_FaultCountZero()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules));

        Assert.Equal(0, pack.FaultCount);
    }

    [Fact]
    public void FindFault_UnknownCode_ReturnsNull()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules, ("0x12.yaml", EngineFaults)));

        Assert.Null(pack.FindFault(0x12, 0x000001));
        Assert.Null(pack.FindFault(0x40, 0x12A4B1)); // same code, other module
    }

    [Fact]
    public void FindModule_UnknownAddress_ReturnsNull()
    {
        var pack = KnowledgePackLoader.Load(Write(MinimalPack, MinimalModules));

        Assert.Null(pack.FindModule(0x77));
    }
}
