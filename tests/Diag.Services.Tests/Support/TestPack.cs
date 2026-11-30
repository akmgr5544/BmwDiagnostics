using Diag.Knowledge.Model;
using Diag.Protocols.Uds;
using Diag.Services.HealthCheck.Model;

namespace Diag.Services.Tests.Support;

/// <summary>Packs, modules and faults built in code. All content is made-up test data.</summary>
internal static class TestPack
{
    public const uint EngineCode = 0x12A4B1;
    public const uint BodyCode = 0x801C20;

    public static KnownModule Module(byte address, string name, bool optional = false) =>
        new(address, LocalizedText.En(name), optional, ["test fixture"]);

    public static FaultInfo Fault(byte module, uint code, Severity severity, string title = "Test fault") =>
        new(module, code, severity, LocalizedText.En(title), null, LocalizedText.En("Test seriousness"), [], null, ["test fixture"]);

    /// <summary>Modules 0x10, 0x12, 0x40 and optional 0x63; Soon fault on 0x12, Info fault on 0x40.</summary>
    public static KnowledgePack DemoLike(params KnownModule[] extraModules) => new(
        "test",
        "0.1.0",
        LocalizedText.En("Test"),
        isDemo: false,
        [
            Module(0x10, "Gateway"),
            Module(0x12, "Engine computer"),
            Module(0x40, "Body computer"),
            Module(0x63, "Rear-seat entertainment", optional: true),
            .. extraModules,
        ],
        [
            Fault(0x12, EngineCode, Severity.Soon, "Exhaust gas sensor reading too low"),
            Fault(0x40, BodyCode, Severity.Info, "Voltage dipped during engine start"),
        ]);

    public static KnowledgePack WithModules(params KnownModule[] modules) =>
        new("test", "0.1.0", LocalizedText.En("Test"), isDemo: false, modules, []);

    public static FoundFault Found(Severity? severity, byte status = 0x09) =>
        new(new DtcRecord(EngineCode, (DtcStatus)status), severity is { } s ? Fault(0x12, EngineCode, s) : null);
}
