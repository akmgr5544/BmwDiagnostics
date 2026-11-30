# Plan 02: Knowledge Packs and Fault Codes (read-only health check) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Read the fault codes from every control unit in the car, explain each one from our own knowledge pack, and produce a health-check report with an honest overall verdict. All of it is read-only, works in the simulator, and is usable from the CLI (`diag scan`).

**Architecture:**
- `Diag.Protocols` gains UDS ReadDTCInformation (`0x19 0x02`) with DTC status parsing.
- `Diag.Simulator` learns to serve fault codes and to simulate a control unit that never answers.
- A new `Diag.Knowledge` library loads and validates versioned YAML knowledge packs that live in `knowledge/`, separate from the code.
- A new `Diag.Services` library holds `HealthCheckService`, which scans the units, joins the codes with the pack and computes the verdict.
- The CLI gets `scan` and `pack-check`.

Clearing codes, the safety guard and the session log are plan 03. Nothing in this plan writes to the car.

**Tech Stack:** .NET 10, C# latest, xUnit 2.9.3 (same as plan 01), System.CommandLine 2.0.0 (already used), **YamlDotNet 16.3.0** (MIT) for the pack files.

**Spec:** `docs/superpowers/specs/2026-11-21-bmw-diagnostics-mvp-design.md`: §3 (lawful knowledge sources), §5 (knowledge model, severities, layering, simulator), §6a (languages), anti-goals in §2. Background: `docs/research/bmw-diagnostic-tools.md` §1 (address ranges: ECUs `0x10–0xEF`, `0xDF` functional; corrected on the F36 to `0x01–0xEF`).

**Plan series:** 01 ENET foundation → **02 knowledge packs and fault codes (this plan)** → 03 safety guard, clean clear and service functions → 04a screen mockups (done, approved 2026-11-21) → 04 Avalonia app → 05 content pass on G30/F36.

## Global Constraints

- **No git commands.** No `git add`, `git commit` or anything else (`CLAUDE.md`). Each task ends with a checkpoint, not a commit.
- **Read-only.** This plan sends only `0x19 0x02` (and the existing `0x22`). No `0x14`, `0x2E`, `0x31` or `0x27`.
- **Clean-room knowledge.** No ISTA, SGBD or other BMW data in `knowledge/`, and none used while writing entries (spec §3). Every module and fault entry lists at least one source. Facts from public sources are restated in our own words; never copy whole lists or tables.
- **Severity is never guessed.** `severity` is `stop`, `soon`, `info` or `unknown`. A code with no pack entry is shown as `Not yet described` with severity unknown. An unknown never produces an "all clear" or "safe" verdict (spec §2 anti-goal: unknown means unknown).
- **Demo data never reaches a real car.** The `knowledge/demo` pack contains made-up entries for the simulator and screenshots. It has `demo: true`, and the CLI refuses to use it unless `--sim` is set.
- **Languages.** Every user-facing pack text is keyed by language (`{ en: "…" }`). English is required; other languages are optional and fall back to English.
- **Platforms and build.** `net10.0`, Windows and macOS, no admin rights. `Nullable`, `TreatWarningsAsErrors` and `ImplicitUsings` come from `Directory.Build.props`. New projects use the `Diag.*` names.
- **Licences.** Add `third_party_licenses/YamlDotNet.LICENSE` (MIT text from the YamlDotNet repository) when the package is added.
- **VIN privacy.** Fake VINs only in tests and fixtures (`WBA00000000000001`). Notes from real cars mask the VIN as `WBA…last4`.

## Review Focus

1. **A code the pack doesn't know, or a unit the pack doesn't name.** The report shows `Not yet described` with severity unknown, the unit as `Control unit 0xNN`, and the verdict is `Unknown`, never `AllClear` or `InfoOnly`. (Task 6 tests.)
2. **A required unit doesn't answer, or refuses `0x19`.** The report is marked incomplete and the verdict is `Incomplete` instead of `AllClear`. An *optional* unit that doesn't answer doesn't count against completeness. (Task 6 tests.)
3. **A malformed fault list from a unit** (length not `2 + 4n`, wrong sub-function echo). `ReadDtcsAsync` throws `FormatException`; the health check marks that one unit `CouldNotRead` and carries on with the rest. (Tasks 1 and 6 tests.)
4. **The gateway rejects an address mid-scan** (HSFZ `IncorrectDestinationAddress`). That unit counts as not present, and the next unit on the same connection still reads correctly. (Task 6 tests.)
5. **Pack authoring mistakes:** a misspelt key, missing English text, a duplicate code, a bad hex value, a fault file for a module that isn't listed, a missing source. Loading fails with every problem listed by file and entry, not on the first one and not with a YAML stack trace. (Task 4 tests.)

## File Structure

```
knowledge/fg-series/      pack.yaml, modules.yaml                 (shipped; real, sourced content only)
knowledge/demo/           pack.yaml, modules.yaml, faults/0x12.yaml, faults/0x40.yaml   (made-up, demo: true)
src/Diag.Protocols/Uds/   DtcStatus.cs, DtcRecord.cs, UdsClient.cs (modified)
src/Diag.Simulator/       VirtualCar.cs, VirtualGateway.cs (modified)
src/Diag.Knowledge/       Diag.Knowledge.csproj
  Model/                  LocalizedText.cs, Severity.cs, KnownModule.cs, FaultInfo.cs, KnowledgePack.cs   (namespace Diag.Knowledge.Model)
  Loading/                KnowledgePackLoader.cs                                                         (namespace Diag.Knowledge.Loading)
  Exceptions/             KnowledgePackException.cs                                                      (namespace Diag.Knowledge.Exceptions)
  Loading/Yaml/           PackFile.cs, ModulesFile.cs, FaultsFile.cs (YAML DTOs, internal)
src/Diag.Services/        Diag.Services.csproj
  HealthCheck/            HealthCheckService.cs, HealthCheckOptions.cs, HealthCheckProgress.cs           (namespace Diag.Services.HealthCheck)
  HealthCheck/Model/      HealthReport.cs, ModuleResult.cs, FoundFault.cs, ModuleStatus.cs, Verdict.cs    (namespace Diag.Services.HealthCheck.Model)
src/Diag.Cli/              Program.cs, ServiceRegistration.cs (DI composition root)
  Features/<Command>/     one folder per command: Discover/, Vin/, Scan/ (ScanCommand, ScanReportWriter, HealthCheckFactory), PackCheck/
  Shared/                 CliConsole, CarConnector, DiagSessionFactory, KnowledgePackSource, ConnectionOptions, SimulatedCar
tests/Diag.Protocols.Tests/   UdsDtcTests.cs
tests/Diag.Transports.Tests/  VirtualGatewayTests.cs (extended)
tests/Diag.Knowledge.Tests/   Loading/LoaderTests.cs, Loading/ValidationTests.cs, Packs/ShippedPackTests.cs, Model/LocalizedTextTests.cs, Exceptions/KnowledgePackExceptionTests.cs, Support/TestPacks.cs
tests/Diag.Services.Tests/    HealthCheck/HealthCheckServiceTests.cs, HealthCheck/Model/VerdictTests.cs, Support/{ManualTimeProvider,ScriptedTransport,CountingTransport,TestPack}.cs
tests/Diag.Cli.Tests/         Features/<Command>/<Command>CommandTests.cs, ServiceRegistrationTests.cs, Support/{CliRunner,FreePorts}.cs
docs/notes/fault-scan-findings.md   (written in Task 8)
```

Out of scope here, on purpose: clearing codes (plan 03); occurrence counts, mileage and freeze frames (they need BMW-specific extended-data records, learned from the cars in plan 05); the SQLite session log (plan 03); `Diag.Core` (no shared type needs it yet).

---

### Task 1: UDS ReadDTCInformation (`0x19 0x02`)

**Files:**
- Create: `src/Diag.Protocols/Uds/DtcStatus.cs`, `src/Diag.Protocols/Uds/DtcRecord.cs`
- Modify: `src/Diag.Protocols/Uds/UdsClient.cs`
- Test: `tests/Diag.Protocols.Tests/UdsDtcTests.cs` (uses the existing `FakeTransport`)

**Interfaces:**
- Consumes: `UdsClient`, `IDiagTransport` (plan 01).
- Produces:
  - `[Flags] enum DtcStatus : byte`, using the ISO 14229-1 status bits: `TestFailed = 0x01`, `TestFailedThisOperationCycle = 0x02`, `Pending = 0x04`, `Confirmed = 0x08`, `TestNotCompletedSinceLastClear = 0x10`, `TestFailedSinceLastClear = 0x20`, `TestNotCompletedThisOperationCycle = 0x40`, `WarningIndicatorRequested = 0x80`.
  - `readonly record struct DtcRecord(uint Code, DtcStatus Status)`, with `bool IsActive => Status.HasFlag(DtcStatus.TestFailed)` and `string CodeText => Code.ToString("X6")`.
  - On `UdsClient`:
    - `Task<IReadOnlyList<DtcRecord>> ReadDtcsAsync(byte target, CancellationToken ct)`
    - `Task<IReadOnlyList<DtcRecord>> ReadDtcsAsync(byte target, TimeSpan firstResponseTimeout, CancellationToken ct)`. The timeout replaces `P2` for this one request only; P2* after "response pending" is unchanged.

Request: `19 02 FF` (report DTCs by status mask, all bits). Positive response data after `0x59`: `02` (echo, checked through the existing echo mechanism), one availability-mask byte, then 4-byte records `<hi> <mid> <lo> <status>`. Code = `hi << 16 | mid << 8 | lo`. If the data after `0x59` is shorter than 2 bytes or `(length − 2) % 4 != 0`, throw `FormatException($"Control unit 0x{target:X2} sent a fault list in an unexpected format.")`.

- [ ] **Step 1: Write the failing tests** in `UdsDtcTests`:
  - `ReadDtcs_TwoRecords_ParsesCodesAndStatus`:
    - The reply `59 02 FF 12 A4 B1 09 80 1C 20 08` from `0x12` gives `[(0x12A4B1, TestFailed|Confirmed), (0x801C20, Confirmed)]`.
    - The sent request is exactly `19 02 FF` to target `0x12`.
  - `ReadDtcs_NoRecords_ReturnsEmpty`: the reply is `59 02 FF`.
  - `ReadDtcs_TruncatedRecord_ThrowsFormatException`: `59 02 FF 12 A4`.
  - `ReadDtcs_OnlySubFunctionByte_ThrowsFormatException`: `59 02`.
  - `ReadDtcs_WrongSubFunctionEcho_IsSkippedAndTimesOut`: the reply is `59 0A FF`; with `P2 = 100 ms` this throws `TimeoutException`.
  - `ReadDtcs_FirstResponseTimeoutOverride_TimesOutEarly`: with `P2 = 2 s`, no reply and a 150 ms override, it throws `TimeoutException` in under 1 s.
  - `DtcRecord_IsActiveAndCodeText`: `(0x0012AB, TestFailed).CodeText == "0012AB"` and `IsActive`; status `Confirmed` alone is not active.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Protocols.Tests`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** `DtcStatus` and `DtcRecord`, then add a `TimeSpan p2` parameter to the private `SendAsync` (the public `SendAsync` passes `P2`) and the two `ReadDtcsAsync` overloads.
- [ ] **Step 4: Run** `dotnet test tests/Diag.Protocols.Tests`. Expected: all PASS, including the plan 01 tests.
- [ ] **Checkpoint.** Tell the owner Task 1 is done. No commit.

---

### Task 2: Simulator serves fault codes and silent units

**Files:**
- Modify: `src/Diag.Simulator/VirtualCar.cs`, `src/Diag.Simulator/VirtualGateway.cs`
- Test: `tests/Diag.Transports.Tests/VirtualGatewayTests.cs` (add tests)

**Interfaces:**
- Consumes: `DtcRecord`, `DtcStatus` (Task 1).
- Produces: `VirtualCar` gains two optional trailing parameters, so existing callers still compile:
  - `IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? Dtcs = null`
  - `IReadOnlySet<byte>? SilentEcus = null`

Behaviour:
- Known ECUs = the gateway, `Dids` keys, `Dtcs` keys and `SilentEcus`. Unknown targets still get `IncorrectDestinationAddress`.
- A silent ECU gets the HSFZ `Ack` and then nothing (no response-pending either).
- `19 02 <mask>` to a known ECU returns `59 02 FF` followed by the ECU's records whose `(status & mask) != 0`. An ECU with no `Dtcs` entry returns `59 02 FF` with no records.
- `0x22` behaviour is unchanged. Any other request still gets `7F <sid> 11`.

- [ ] **Step 1: Write the failing tests** (raw TCP plus the plan 01 codec, as the existing tests do):
  - `ReadDtcs_EcuWithTwoCodes_ReturnsBothRecords`.
  - `ReadDtcs_MaskFiltersRecords`: mask `0x01` returns only the record with `TestFailed`.
  - `ReadDtcs_KnownEcuWithoutDtcs_ReturnsEmptyList`: the gateway answers `59 02 FF`.
  - `SilentEcu_SendsAckButNoResponse`: after the Ack, nothing arrives within 300 ms.
  - `ExistingCarWithoutDtcs_StillServesVin`: a plan 01-style `VirtualCar` still answers `22 F1 90`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Transports.Tests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Replace the `uds.Length != 3 || uds[0] != 0x22` check in `Answer` with a switch on the service id. Return `null` from `Answer` for silent ECUs, and have `HandleDiagnosticAsync` skip the pending frames and the response when it does.
- [ ] **Step 4: Run** `dotnet test tests/Diag.Transports.Tests`. Expected: all PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 3: Knowledge model and pack loader

**Files:**
- Create: `src/Diag.Knowledge/Diag.Knowledge.csproj` (package `YamlDotNet` 16.3.0), `Model/{LocalizedText,Severity,KnownModule,FaultInfo,KnowledgePack}.cs`, `Loading/KnowledgePackLoader.cs`, `Exceptions/KnowledgePackException.cs`, `Loading/Yaml/{PackFile,ModulesFile,FaultsFile}.cs`
- Create: `tests/Diag.Knowledge.Tests/Diag.Knowledge.Tests.csproj`, `Support/TestPacks.cs`, `Loading/LoaderTests.cs`, `Model/LocalizedTextTests.cs`, `Exceptions/KnowledgePackExceptionTests.cs`
- Create: `third_party_licenses/YamlDotNet.LICENSE`
- Modify: `Diag.slnx` (add both projects)

**Interfaces:**
- Produces:
  - `sealed record LocalizedText(IReadOnlyDictionary<string, string> Values)`, with `string Get(string language)` (falls back to `"en"`) and `static LocalizedText En(string text)`.
  - `enum Severity { Unknown, Info, Soon, Stop }`. The order is the seriousness order; `Unknown` is the default.
  - `sealed record KnownModule(byte Address, LocalizedText Name, bool Optional, IReadOnlyList<string> Sources)`.
  - `sealed record FaultInfo(byte Module, uint Code, Severity Severity, LocalizedText Title, LocalizedText? Meaning, LocalizedText? Seriousness, IReadOnlyList<LocalizedText> Causes, LocalizedText? Advice, IReadOnlyList<string> Sources)`.
  - `sealed class KnowledgePack(string id, string version, LocalizedText title, bool isDemo, IEnumerable<KnownModule> modules, IEnumerable<FaultInfo> faults)`, with:
    - `string Id`, `string Version`, `LocalizedText Title`, `bool IsDemo`
    - `IReadOnlyList<KnownModule> Modules` (sorted by address)
    - `int FaultCount`
    - `KnownModule? FindModule(byte address)`, `FaultInfo? FindFault(byte module, uint code)`
    - The public constructor lets other test projects build packs in code.
  - `sealed class KnowledgePackException(IReadOnlyList<string> problems) : Exception`. `Message` joins the problems with newlines.
  - `static class KnowledgePackLoader`, with `static KnowledgePack Load(string directory)`.

**Pack format** (camelCase keys; hex values are quoted strings so YAML doesn't parse them as numbers):

```yaml
# pack.yaml
schema: 1
id: fg-series
version: 0.1.0
title: { en: "F and G series" }
demo: false

# modules.yaml
modules:
  - address: "0x12"
    name: { en: "Engine computer" }
    optional: false
    sources: ["https://… (forum post, 2024)", "observed on owner's G30, 2026-12-01"]

# faults/0x12.yaml   (one file per module; file name is informational, `module` decides)
module: "0x12"
faults:
  - code: "0x12A4B1"
    severity: soon
    title: { en: "…" }
    meaning: { en: "…" }        # optional: "What it means"
    seriousness: { en: "…" }    # "How serious is it?"
    causes: [ { en: "…" }, { en: "…" } ]   # optional
    advice: { en: "…" }         # optional: "What you can do"
    sources: ["…"]
```

`faults/` is optional (a pack may have no fault entries yet). `optional` defaults to `false`.

- [ ] **Step 1: Write the failing tests.**
  - `TestPacks` writes YAML strings into a fresh temp directory per test: `TestPacks.Write(string packYaml, string modulesYaml, params (string FileName, string Yaml)[] faults) → string directory`, plus `TestPacks.MinimalPack`, `TestPacks.MinimalModules` and `TestPacks.EngineFaults` constants.
  - Tests in `LoaderTests`:
    - `Load_MinimalPack_ReadsIdVersionTitleAndDemoFlag`.
    - `Load_Modules_SortedByAddress_WithOptionalDefaultFalse`.
    - `Load_FaultEntry_AllFieldsMapped`: code `0x12A4B1`, severity `Soon`, two causes, sources.
    - `Load_NoFaultsDirectory_IsValid_FaultCountZero`.
    - `FindFault_UnknownCode_ReturnsNull`, and `FindModule_UnknownAddress_ReturnsNull`.
    - `LocalizedText_Get_FallsBackToEnglish`: `{ en: "Oil", de: "Öl" }.Get("de") == "Öl"`, `.Get("fr") == "Oil"`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Knowledge.Tests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
  - Deserialize into internal mutable DTOs in `Loading/Yaml/` with `CamelCaseNamingConvention` and *without* `IgnoreUnmatchedProperties`, so unknown keys are errors.
  - Map the DTOs to the public records.
  - Load the `faults/*.yaml` files in ordinal file-name order.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 4: Pack validation

**Files:**
- Modify: `src/Diag.Knowledge/Loading/KnowledgePackLoader.cs`
- Test: `tests/Diag.Knowledge.Tests/Loading/ValidationTests.cs`

**Interfaces:**
- Consumes: Task 3.
- Produces: `KnowledgePackLoader.Load` throws one `KnowledgePackException` listing **every** problem it found. Each problem names the file and, where there is one, the entry: `faults/0x12.yaml, code 0x12A4B1: severity "soon" needs "seriousness" text`.

Rules:
1. `pack.yaml` and `modules.yaml` must exist. `schema` must be `1`. `id` matches `^[a-z0-9-]+$`, and `version` matches `^\d+\.\d+\.\d+$`.
2. Addresses match `^0x[0-9A-F]{2}$` and codes match `^0x[0-9A-F]{6}$`, ignoring case for the hex digits.
3. Every `LocalizedText` has a non-blank `en`.
4. Every module and every fault has at least one non-blank source.
5. Severity is one of `stop`, `soon`, `info` or `unknown`. `stop` and `soon` need `seriousness` text.
6. No duplicate module addresses. No duplicate codes within one module, even across files.
7. A fault file's `module` must be listed in `modules.yaml`.
8. YAML syntax errors and unknown keys become problems in the form `<file>: line <n>: <reason>`, never a raw YamlDotNet exception.

- [ ] **Step 1: Write the failing tests**, one per rule, each asserting that `Problems` contains a line with the file name and the key fact:
  - `MissingModulesFile_IsReported`
  - `WrongSchemaVersion_IsReported`
  - `BadVersionString_IsReported`
  - `BadAddressHex_IsReported` (`"0x1"`)
  - `BadCodeHex_IsReported` (`"12A4B1"` without `0x`)
  - `MissingEnglishTitle_IsReported` (`title: { de: "…" }`)
  - `ModuleWithoutSource_IsReported`
  - `FaultWithoutSource_IsReported`
  - `SoonWithoutSeriousness_IsReported`
  - `UnknownSeverityWord_IsReported` (`severity: bad`)
  - `DuplicateCodeAcrossTwoFiles_IsReported`
  - `FaultFileForUnlistedModule_IsReported`
  - `MisspeltKey_IsReportedWithLine` (`titel:`)
  - `TwoProblems_BothReported` (proves the loader doesn't stop at the first problem)
- [ ] **Step 2: Run.** Expected: FAIL.
- [ ] **Step 3: Implement.** Collect problems in a list while mapping, and throw once at the end if the list isn't empty. Catch `YamlException` per file and record `Start.Line`.
- [ ] **Step 4: Run** `dotnet test tests/Diag.Knowledge.Tests`. Expected: all PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 5: Shipped packs (`fg-series` and `demo`)

**Files:**
- Create: `knowledge/fg-series/pack.yaml`, `knowledge/fg-series/modules.yaml`
- Create: `knowledge/demo/pack.yaml`, `knowledge/demo/modules.yaml`, `knowledge/demo/faults/0x12.yaml`, `knowledge/demo/faults/0x40.yaml`
- Create: `tests/Diag.Knowledge.Tests/Packs/ShippedPackTests.cs`
- Modify: `tests/Diag.Knowledge.Tests/Diag.Knowledge.Tests.csproj` (copy `../../knowledge/**` to the output as `knowledge/**`)

**Content:**
- `fg-series` 0.1.0, `demo: false`. It contains only the gateway: `0x10`, `{ en: "Gateway" }`, required. Its sources are the public HSFZ references cited in `docs/research/bmw-diagnostic-tools.md` §1 (Quantex HSFZ notes, Scapy HSFZ docs). There are **no fault entries**: real entries are written in plan 05 from what the cars report.
- `demo` 0.1.0, `demo: true`, title `{ en: "Demo car (made-up data)" }`. Every source is `"made-up demo data, not real"`. It matches the approved mockups:
  - Modules: `0x10` Gateway, `0x12` Engine computer, `0x40` Body computer, `0x63` Rear-seat entertainment (`optional: true`).
  - `0x12A4B1` on `0x12`: soon, "Exhaust gas sensor reading too low", with the meaning, seriousness, three causes and advice text from mockup screen 04.
  - `0x801C20` on `0x40`: info, "Voltage dipped during engine start".

- [ ] **Step 1: Write the failing tests:**
  - `FgSeries_LoadsWithoutProblems_IsNotDemo`.
  - `Demo_LoadsWithoutProblems_IsDemo_HasTwoFaults`.
  - `Demo_EverySource_SaysMadeUp`.
- [ ] **Step 2: Run.** Expected: FAIL (files missing).
- [ ] **Step 3: Write the YAML files** and the csproj copy item.
- [ ] **Step 4: Run** `dotnet test tests/Diag.Knowledge.Tests`. Expected: all PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 6: Health check service

**Files:**
- Create: `src/Diag.Services/Diag.Services.csproj` (references Diag.Protocols and Diag.Knowledge), and under `src/Diag.Services/HealthCheck/`: `HealthCheckService.cs`, `HealthCheckOptions.cs`, `HealthCheckProgress.cs`, plus `Model/{HealthReport,ModuleResult,FoundFault,ModuleStatus,Verdict}.cs`
- Create: `tests/Diag.Services.Tests/Diag.Services.Tests.csproj` (references Services, Simulator and Transports), `HealthCheck/HealthCheckServiceTests.cs`, `HealthCheck/Model/VerdictTests.cs`, `Support/*`
- Modify: `Diag.slnx`

**Interfaces:**
- Consumes: `UdsClient.ReadDtcsAsync` and `DtcRecord` (Task 1), `KnowledgePack` (Task 3), `HsfzException.Control` (plan 01).
- Produces:
  - `enum ModuleStatus { Ok, HasFaults, NoReply, NotPresent, CouldNotRead }`.
  - `sealed record FoundFault(DtcRecord Dtc, FaultInfo? Info)`, with `Severity Severity => Info?.Severity ?? Severity.Unknown` and `bool IsDescribed => Info is not null`.
  - `sealed record ModuleResult(byte Address, KnownModule? Module, ModuleStatus Status, IReadOnlyList<FoundFault> Faults, string? Detail)`, with `bool Optional => Module?.Optional ?? false`.
  - `enum Verdict { AllClear, InfoOnly, Incomplete, CheckSoon, Unknown, StopDriving }`. Higher values win.
  - `sealed record HealthReport(DateTimeOffset StartedAt, TimeSpan Duration, IReadOnlyList<ModuleResult> Modules)`, with:
    - `IEnumerable<ModuleResult> Present` (status is not `NotPresent`)
    - `bool IsComplete`: no non-optional module is `NoReply` or `CouldNotRead`
    - `Verdict Verdict`
  - `sealed record HealthCheckOptions(bool ProbeAllAddresses = false)`, with `TimeSpan ProbeTimeout { get; init; } = 250 ms`.
  - `sealed record HealthCheckProgress(int Done, int Total, byte Address)`.
  - `sealed class HealthCheckService(UdsClient client, KnowledgePack pack, TimeProvider? time = null)`, with `Task<HealthReport> RunAsync(HealthCheckOptions options, IProgress<HealthCheckProgress>? progress, CancellationToken ct)`.

**Verdict rule**, which takes the highest value that applies:
- `StopDriving` if any fault is `Stop`;
- `Unknown` if any fault is `Unknown`;
- `CheckSoon` if any fault is `Soon`;
- `Incomplete` if `!IsComplete`;
- `InfoOnly` if any fault is `Info`;
- otherwise `AllClear`.

**Scan:**
1. Read every pack module in address order with the client's normal `P2`.
2. If `ProbeAllAddresses` is set, then also read each address from `0x10` to `0xEF`, except `0xDF` and the pack's own addresses, with `ProbeTimeout`. Probed addresses that time out or are rejected are **left out** of the report; probed addresses that answer (positive or negative) are included with `Module = null`.
3. Units are read one at a time on the one connection. Report progress after each address.

Outcome per pack module:
- positive answer with no records → `Ok`
- records → `HasFaults`, each record joined with `pack.FindFault(address, code)`
- `TimeoutException` → `NoReply`
- `HsfzException` with `Control == IncorrectDestinationAddress` → `NotPresent`
- `UdsNegativeResponseException` or `FormatException` → `CouldNotRead`, with `Detail = ex.Message`

Any other `HsfzException` (connection lost) and cancellation propagate.

- [ ] **Step 1: Write the failing tests.**
  - `VerdictTests` builds `HealthReport`s directly:
    - `NoFaults_AllRequiredAnswered_IsAllClear`.
    - `OnlyInfo_IsInfoOnly`.
    - `Info_AndRequiredNoReply_IsIncomplete`.
    - `OptionalNoReply_StaysAllClear`.
    - `Soon_IsCheckSoon`.
    - `SoonAndUndescribed_IsUnknown` (Review Focus 1).
    - `StopAndUnknown_IsStopDriving`.
  - `HealthCheckServiceTests` runs against `VirtualGateway` + `EnetTransport` + `UdsClient` with `P2 = 300 ms`, using a pack built in code:
    - `DemoLikeCar_ReportsFaultsJoinedWithPack`:
      - Pack modules `0x10`, `0x12`, `0x40`, and `0x63` (optional).
      - The car has `0x12A4B1/0x09` on `0x12` and `0x801C20/0x08` on `0x40`, and `0x63` is silent.
      - Expected statuses: `0x10` Ok, `0x12` HasFaults (described, Soon, active), `0x40` HasFaults (Info, stored), `0x63` NoReply.
      - The verdict is `CheckSoon` and `IsComplete` is true.
    - `UndescribedCode_HasNullInfo_VerdictUnknown`.
    - `PackModuleNotInCar_IsNotPresent_AndNextModuleStillReads` (Review Focus 4: pack lists `0x20`, which the car doesn't have, then `0x40`).
    - `RequiredModuleSilent_ReportIncomplete`.
    - `ProbeAll_FindsUnlistedEcu_WithNullModule`: the car has an extra ECU `0x29` that the pack doesn't name.
    - `ProbeAll_SkipsFunctionalAddress0xDF_AndPackAddresses`: assert the sent targets with a counting transport wrapper.
    - `MalformedFaultList_MarksOneModuleCouldNotRead_OthersStillRead` (Review Focus 3). Use a small `IDiagTransport` test double that returns `59 02 FF 12 A4` for `0x12` and `59 02 FF` for the others.
    - `Progress_ReportsEachAddress_EndingAtTotal`.
    - `StartedAtAndDuration_UseTimeProvider`: use a manual `TimeProvider` subclass in the test project, so no extra package is needed.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests`. Expected: FAIL.
- [ ] **Step 3: Implement** the records, the verdict as a computed property on `HealthReport`, and `RunAsync` as described above.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: all PASS.
- [ ] **Checkpoint.** No commit.

---

### Task 7: CLI `scan` and `pack-check`

**Files:**
- Create: `src/Diag.Cli/Features/Scan/ScanCommand.cs`, `src/Diag.Cli/Features/PackCheck/PackCheckCommand.cs` (feature folders, owner's choice 2026-11-30)
- Modify:
  - `src/Diag.Cli/Program.cs` (register the commands; add `ExitPackError = 4`)
  - `src/Diag.Cli/Shared/SimulatedCar.cs` (the demo car)
  - `src/Diag.Cli/Diag.Cli.csproj` (reference Services and Knowledge; copy `../../knowledge/**` to the output as `knowledge/**`)
- Test: `tests/Diag.Cli.Tests/Features/Scan/ScanCommandTests.cs`, `Features/PackCheck/PackCheckCommandTests.cs`

**Interfaces:**
- Consumes: `HealthCheckService` and `HealthReport` (Task 6), `KnowledgePackLoader` (Task 3), the shipped packs (Task 5).
- Produces:
  - `SimulatedCar` serves the demo car: VIN `WBA00000000000001`, gateway `0x10`, `0x12A4B1` with status `0x09` on `0x12`, `0x801C20` with status `0x08` on `0x40`, and `0x63` silent.
  - `diag scan [--host <ip>] [--sim] [--probe-all] [--pack <dir>]`. Without `--host` or `--sim` it discovers first, like `vin`. The default pack is `<AppContext.BaseDirectory>/knowledge/demo` with `--sim`, otherwise `…/knowledge/fg-series`.
  - `diag pack-check <dir>`.

**Output of `scan`** (stdout):
- `Checked {present count} control units in {seconds:0.0} s.`
- `Verdict: {text}`, where the text is:
  - AllClear: `No problems found.`
  - InfoOnly: `Only information messages. Nothing needs fixing.`
  - Incomplete: `No problems found, but some control units didn't answer.`
  - CheckSoon: `Get it checked soon.`
  - Unknown: `Some problems aren't described yet, so we can't say how serious they are. Have them checked.`
  - StopDriving: `Stop driving and get help.`
- One line per fault: `  [{stop|soon|info|unknown}] {unit} · {CodeText} · {title} ({active|stored})`. `{unit}` is the English module name or `Control unit 0x{addr:X2}`, and `{title}` is the English title or `Not yet described`.
- One line per unit that isn't OK: `  [no reply] {unit}` (with ` (optional, may not be fitted)` appended when the module is optional), or `  [couldn't read] {unit}: {detail}`.

**Output of `pack-check`:** `Pack {id} {version}: {n} modules, {m} fault entries. OK.` on success.

Exit codes:
- `scan`: 0 when the scan completes (whatever it found), 2 no car (exact "no car" message), 3 communication error, 4 pack error.
- `pack-check`: 0 when valid; 4 with each problem written to `error`.

- [ ] **Step 1: Write the failing tests** in `ScanCommandTests` / `PackCheckCommandTests`:
  - `Scan_Sim_PrintsVerdictCheckSoon_AndBothFaults_ExitCode0`: the output contains `Verdict: Get it checked soon.`, `Engine computer · 12A4B1 · Exhaust gas sensor reading too low (active)`, `[info] Body computer · 801C20` and `[no reply] Rear-seat entertainment (optional, may not be fitted)`.
  - `Scan_DemoPackWithRealHost_Refused_ExitCode4`: running `--host 127.0.0.1 --pack <output>/knowledge/demo` writes `The demo pack contains made-up data and can't be used with a real car.` to `error`. The pack is checked **before** connecting.
  - `Scan_BrokenPack_PrintsProblems_ExitCode4`: a temp pack with a bad code.
  - `PackCheck_FgSeries_PrintsOk_ExitCode0`.
  - `PackCheck_BrokenPack_ListsProblems_ExitCode4`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Cli.Tests`. Expected: FAIL.
> **Owner decision (2026-11-30): use DI in this task.** Add `Microsoft.Extensions.DependencyInjection` to `Diag.Cli` only; the libraries (`Diag.Protocols`, `Diag.Transports`, `Diag.Knowledge`, `Diag.Services`) stay container-free and keep plain constructor injection.
> - One composition root in `Program.RunAsync` builds a `ServiceProvider`, and the commands get their services from it instead of calling `new` themselves. Keep the injected `output`/`error` writers so the tests still capture output.
> - Register `TimeProvider.System`, a pack source that wraps `KnowledgePackLoader.Load`, and an `IDiagSessionFactory` (Cli-internal) whose `OpenAsync(address, port, tester, ct)` connects `EnetTransport` and returns an `IAsyncDisposable` session exposing the `UdsClient`.
> - `HealthCheckService` needs a connected `UdsClient` and a loaded pack, so it is created per scan with `ActivatorUtilities.CreateInstance<HealthCheckService>(provider, client, pack)`, or through a small factory, never as a singleton.
> - Move `VinCommand` to the same factory so there is one way to open a connection.
> - Add `third_party_licenses/Microsoft.Extensions.DependencyInjection.LICENSE` (MIT).
> - Extra test: `Program_ServiceProvider_ResolvesAllCommandDependencies` builds the provider and resolves every registered service.

- [ ] **Step 3: Implement** the commands, reusing the discovery and connection pattern from `VinCommand` (through the DI-registered session factory; see the note above).
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: all PASS. Then run `dotnet run --project src/Diag.Cli -- scan --sim`. Expected: the verdict line and the four detail lines above.
- [ ] **Checkpoint.** No commit.

---

### Task 8: Scan the real cars. Manual, with the owner.

**This task needs plan 01 Task 8 done first:** the car must connect and read its VIN. Everything here is read-only.

**Files:**
- Create: `docs/notes/fault-scan-findings.md` (mask VINs as `WBA…last4`; codes and addresses are fine to record)

- [ ] **Step 1:** On the G30 (ignition on, engine off), run `dotnet run --project src/Diag.Cli -- scan --probe-all`. Expected: the scan completes with exit code 0 and lists every unit that answered.
- [ ] **Step 2: Record:**
  - which addresses answered;
  - whether absent addresses got the HSFZ `IncorrectDestinationAddress` frame quickly or timed out (this decides whether 250 ms probing is right);
  - how long the full scan took;
  - every code and status byte reported, per unit.
- [ ] **Step 3:** Repeat steps 1–2 on the F36.
- [ ] **Step 4: Decide.**
  - If an assumption was wrong (for example, units refuse `19 02 FF` and want a different mask, or the gateway closes the connection on an unknown address), fix it test-first in Task 1, 2 or 6 and rerun.
  - The address list and codes become the input for plan 05 (module names and fault entries, sourced as in spec §3).
- [ ] **Checkpoint.** Report the findings to the owner. No commit unless the owner asks.
