# Plan 03: Guarded Writes, Clean Clear and Guided CBS Reset Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The first features that change the car, all behind one gate: clean clear of fault codes (UDS `0x14`), a guided CBS reset, an append-only per-car session log, and deletable saved fault lists. All of it works and is tested against the simulator; nothing needs a car.

**Architecture:**
- `Diag.Protocols` gains `0x14`, but the write method and the generic `SendAsync` become `internal`, so nothing outside `Diag.Protocols` and `Diag.Services` can send a write.
- `Diag.Services` gains `Safety/` (guard and limits), `Providers/` (battery and ignition readings), `Actions/` (`GuardedActionRunner`, `WriteContext` and what they run), `ClearFaults/`, `CbsReset/` and `SessionLog/` (SQLite via `Microsoft.Data.Sqlite`). Only `GuardedActionRunner` creates a `WriteContext`; a test fails if that stops being true.
- `Diag.Simulator` learns `0x14` and the misbehaviours the tests need.
- `Diag.Cli` gets `clear`, `cbs-reset` and `snapshots`.

**Tech Stack:** .NET 10, xUnit 2.9.3, System.CommandLine 2.0.0 (already used), **Microsoft.Data.Sqlite** (MIT; use the newest 10.0.x that restores).

**Spec:** `docs/superpowers/specs/2026-12-07-guarded-writes-and-clean-clear-design.md` (approved 2026-12-07), which builds on `docs/superpowers/specs/2026-11-21-bmw-diagnostics-mvp-design.md` §5, §6, §6a.

**Plan series:** 01 ENET → 02 knowledge packs and fault codes → **03 guarded writes, clean clear, guided CBS reset (this plan)** → 04 Avalonia app → 05 content pass on G30/F36.

## Global Constraints

- **No git commands.** Each task ends with a checkpoint (build and tests green, files listed), not a commit (`CLAUDE.md`).
- **No car is available.** Nothing in this plan is verified on a real car. The real-car check is the deferred checklist in Task 12 and is not a release gate for this plan.
- **No invented identifiers.** No DID or routine id for voltage, ignition, engine state or CBS values is added. Only simulator test values, labelled as made-up. On a real car those readings are `Unavailable`.
- **No bypass.** Only `GuardedActionRunner` may create a `WriteContext`; only `WriteContext` may call `UdsClient.ClearDiagnosticInformationAsync`.
- **Thresholds (spec §6a):** clear needs ≥ 12.0 V, CBS reset ≥ 12.2 V; ignition on and engine off. An unreadable value means the owner must confirm; it is never assumed fine. NaN, infinity and values ≤ 0 count as unreadable.
- **Log rules:** audit log is append-only (database triggers). The audit log never holds fault codes. If the log or the saved fault list cannot be written, the action does not run.
- **Clean-room and privacy:** fake VINs only in tests (`WBA00000000000001`); no BMW data; UI text in plain English, each message says what to do.
- **Build:** `net10.0`, `TreatWarningsAsErrors` (from `Directory.Build.props`). Add `third_party_licenses/Microsoft.Data.Sqlite.LICENSE` (MIT text from the project's repository) when the package is added.
- **Layout:** concern folders inside libraries, feature folders in the CLI, tests mirror the source folders.

## Review Focus

1. **A unit answers the clear but is silent on the re-read.** It is reported as "not confirmed cleared" and never as cleared. (Task 7)
2. **Voltage exactly at the threshold, and NaN or a negative reading.** 12.0 V passes the clear and 11.9 V is refused; NaN is treated as unreadable and triggers the owner question. (Task 5)
3. **Input ends (EOF) at a prompt.** It counts as "no": nothing is written and the exit code is 5. (Task 9)
4. **Cancellation (Ctrl+C) halfway through a clear.** The saved fault list exists, the audit log has an "interrupted" entry naming how far it got, and the exception still reaches the caller. (Task 7)
5. **A car with no stored faults.** No confirmation question, no `0x14` sent, no saved fault list, and the report says nothing needed clearing. (Task 7)

## File Structure

```
src/Diag.Protocols/Uds/          UdsClient.cs, UdsNegativeResponseException.cs (modified), Diag.Protocols.csproj (InternalsVisibleTo)
src/Diag.Simulator/              VirtualCar.cs, VirtualGateway.cs (modified)
src/Diag.Services/
  Safety/                        SafetyLimits.cs, OwnerFact.cs, GuardResult.cs, SafetyGuard.cs
  Providers/                     IgnitionState.cs, IBatteryVoltageSource.cs, IIgnitionStateSource.cs, UnavailableReadings.cs
  Actions/                       IActionPrompt.cs, ActionSummary.cs, ActionContext.cs, WriteContext.cs, GuardedAction.cs,
                                 RunResult.cs, GuardedActionRunner.cs
  SessionLog/                    LogStep.cs, LogEntry.cs, ISessionLog.cs
  Snapshots/                     IFaultSnapshotStore.cs, SavedFault.cs, FaultSnapshot.cs, SnapshotRetention.cs
  Storage/                       CarStorePaths.cs, CarStore.cs, CarStore.Snapshots.cs, StoreSettings.cs
  ClearFaults/                   ClearFaultsAction.cs, ClearOptions.cs, ClearReport.cs, ClearClassifier.cs
  CbsReset/                      CbsItem.cs, ICbsSource.cs, GuidedCbsResetAction.cs, CbsResetReport.cs
src/Diag.Cli/
  Shared/                        CliConsole.cs (modified), ConsolePrompt.cs, StoreOptions.cs, CarStoreOpener.cs, SimulatedVehicleState.cs, PackLoading.cs
  Features/Clear/                ClearCommand.cs, ClearReportWriter.cs
  Features/CbsReset/             CbsResetCommand.cs
  Features/Snapshots/            SnapshotsCommand.cs
tests/ (mirror)                  Diag.Protocols.Tests/UdsWriteTests.cs; Diag.Transports.Tests/VirtualGatewayClearTests.cs;
                                 Diag.Services.Tests/{Safety,Actions,Storage,Snapshots,ClearFaults,CbsReset}/; Diag.Cli.Tests/Features/{Clear,CbsReset,Snapshots}/
docs/notes/plan-03-real-car-checklist.md
```

---

### Task 1: UDS clear, hard-to-reach write path, busy retry and pending cap

**Files:**
- Modify: `src/Diag.Protocols/Uds/UdsClient.cs`, `src/Diag.Protocols/Uds/UdsNegativeResponseException.cs`, `src/Diag.Protocols/Diag.Protocols.csproj`
- Test: `tests/Diag.Protocols.Tests/UdsWriteTests.cs`

**Interfaces:**
- Produces on `UdsClient`:
  - `internal Task ClearDiagnosticInformationAsync(byte target, CancellationToken ct)`: sends `14 FF FF FF`, accepts a `54` answer.
  - `internal Task<UdsResponse> SendAsync(byte target, ReadOnlyMemory<byte> request, CancellationToken ct)`: was public, now internal.
  - `public int BusyRetries { get; set; } = 3`, `public TimeSpan BusyRetryDelay { get; set; } = 200 ms`, `public int MaxResponsePending { get; set; } = 50`.
- `InternalsVisibleTo`: `Diag.Services`, `Diag.Protocols.Tests` (use `<InternalsVisibleTo Include=…/>` in the csproj, like `Diag.Cli.csproj`).

- [ ] **Step 1: Write the failing tests** in `UdsWriteTests.cs` using `FakeTransport` (set `BusyRetryDelay = TimeSpan.Zero`):
  - `Clear_SendsAllGroupsRequest`: reply `54`; `Sent[0].Data` equals `14 FF FF FF`.
  - `Clear_NegativeResponse_ThrowsWithCode`: reply `7F 14 22` throws `UdsNegativeResponseException` with `ResponseCode == 0x22`.
  - `Busy_ThenAnswer_RetriesAndSucceeds`: script `7F 19 21`, then second request `59 02 FF`; `ReadDtcsAsync` returns an empty list; `Sent.Count == 2`.
  - `Busy_Exhausted_ThrowsBusyAfterRetries`: `BusyRetries = 2`, three scripts of `7F 19 21`; throws `UdsNegativeResponseException` with `ResponseCode == 0x21`; `Sent.Count == 3`.
  - `ResponsePending_MoreThanCap_ThrowsPendingTimeout`: `MaxResponsePending = 3`, one script of four `7F 19 78`; throws `UdsResponsePendingTimeoutException`; `Sent.Count == 1`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Protocols.Tests --filter UdsWriteTests`. Expected: FAIL (compile errors: members missing).
- [ ] **Step 3: Implement** the members above. Busy retry wraps the private send: on `7F sid 21`, wait `BusyRetryDelay` and resend up to `BusyRetries` times, then throw the negative response. Count "response pending" frames per request and throw `UdsResponsePendingTimeoutException(target)` past the cap. Add `0x21 => "busy, try again"` to `Describe`.
- [ ] **Step 4: Run** `dotnet build Diag.slnx && dotnet test Diag.slnx`. Expected: all green (existing 135 tests included; if a test used the public `SendAsync`, `InternalsVisibleTo` covers it).
- [ ] **Step 5: Checkpoint.** Tell the owner which files changed.

---

### Task 2: Simulator learns `0x14` and misbehaviour

**Files:**
- Modify: `src/Diag.Simulator/VirtualCar.cs`, `src/Diag.Simulator/VirtualGateway.cs`
- Test: `tests/Diag.Transports.Tests/VirtualGatewayClearTests.cs`

**Interfaces:**
- Produces: new optional `VirtualCar` parameters, after `SilentEcus`:
  - `IReadOnlyDictionary<byte, IReadOnlyList<DtcRecord>>? ReraisedAfterClear = null`: codes that exist again once the unit is cleared.
  - `IReadOnlyDictionary<byte, byte>? ClearRefusals = null`: unit → negative response code for `14`.
  - `IReadOnlySet<byte>? SilentAfterClear = null`: units that stop answering after being cleared.
  - `IReadOnlyDictionary<byte, int>? BusyBeforeAnswer = null`: unit → how many requests get `7F sid 21` before the next one is answered.
- Produces on `VirtualGateway`: `public IReadOnlyList<byte> ClearedUnits` (units that received an accepted `14`, in order; thread-safe snapshot).
- Behaviour: fault lists become mutable per unit; `14 FF FF FF` empties the unit's list, then adds its `ReraisedAfterClear` codes, answers `54`; a refused unit answers `7F 14 <nrc>` and is not cleared; a `SilentAfterClear` unit never answers after its clear.

- [ ] **Step 1: Write failing tests** (same style as `VirtualGatewayTests`; use `EnetTransport.ConnectAsync` and `UdsClient`; `UdsClient`'s internals are visible only to Services, so send raw `14 FF FF FF` through `RawHsfz`): a clear empties the list (`19 02 0D` before and after); `ReraisedAfterClear` codes appear after; `ClearRefusals` answers `7F 14 22` and leaves the list; `SilentAfterClear` leaves the later read unanswered; `BusyBeforeAnswer = 2` answers two requests with `7F 19 21` and the third normally; `ClearedUnits` lists accepted clears in order and excludes refused ones.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Transports.Tests --filter VirtualGatewayClearTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Copy `car.Dtcs` into a `Dictionary<byte, List<DtcRecord>>` guarded by a lock; `AnswerReadDtcs` reads it; add the `0x14` case to the `Answer` switch.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 3: Per-car store and append-only audit log

**Files:**
- Modify: `src/Diag.Services/Diag.Services.csproj` (add `Microsoft.Data.Sqlite`, `InternalsVisibleTo Diag.Services.Tests` if needed)
- Create: `third_party_licenses/Microsoft.Data.Sqlite.LICENSE`; in `src/Diag.Services/SessionLog/`: `LogStep.cs`, `LogEntry.cs`, `ISessionLog.cs`, `CarStorePaths.cs`, `CarStore.cs`
- Test: `tests/Diag.Services.Tests/SessionLog/CarStoreTests.cs`

**Interfaces:**
- Produces:
  - `enum LogStep { PreCheck, Summary, Confirmation, Action, Verification, Result, Snapshot, Interrupted }`
  - `record LogEntry(DateTimeOffset At, string ActionId, LogStep Step, byte? Unit, string Detail)`
  - `interface ISessionLog { Task AppendAsync(LogEntry entry, CancellationToken ct); Task<IReadOnlyList<LogEntry>> ReadAllAsync(CancellationToken ct); }`
  - `static class CarStorePaths { static string FileFor(string dataDir, string vin) }`: `<dataDir>/cars/<first 32 hex chars of SHA-256 of the upper-case VIN>.sqlite`.
  - `sealed partial class CarStore : ISessionLog, IAsyncDisposable` with `static Task<CarStore> OpenAsync(string path, string vin, TimeProvider time, CancellationToken ct)` and `static Task<CarStore> OpenExistingAsync(string path, TimeProvider time, CancellationToken ct)`, `string Vin`, `string FileKey` (first 8 chars of the file name).
- Schema: `meta(key, value)` holds the VIN; `audit_log(id, at_utc, action_id, step, unit, detail)` with `BEFORE UPDATE` and `BEFORE DELETE` triggers that `RAISE(ABORT, …)`. Each connection runs `PRAGMA foreign_keys=ON; PRAGMA secure_delete=ON`. Opening a file whose stored VIN differs throws `InvalidOperationException`.

- [ ] **Step 1: Write failing tests** (temp directory per test): `FileFor_SameVin_SameFile`; `FileFor_DifferentVins_DifferentFiles`; `FileFor_NameDoesNotContainTheVin`; `Append_ThenReadAll_ReturnsEntriesInOrder`; `AuditLog_UpdateAndDelete_AreRejectedByTheDatabase` (raw `SqliteConnection` on the file, both throw `SqliteException`); `Open_FileOfAnotherCar_Throws`; `OpenExisting_ReadsTheVin`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter CarStoreTests`. Expected: FAIL (compile).
- [ ] **Step 3: Implement** the types above.
- [ ] **Step 4: Run** `dotnet test tests/Diag.Services.Tests`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 4: Saved fault lists, retention setting

**Files:**
- Create: `IFaultSnapshotStore.cs`, `SavedFault.cs`, `FaultSnapshot.cs`, `CarStore.Snapshots.cs`, `StoreSettings.cs`, `SnapshotRetention.cs` (all in `src/Diag.Services/SessionLog/`)
- Test: `tests/Diag.Services.Tests/SessionLog/FaultSnapshotTests.cs`, `StoreSettingsTests.cs`

**Interfaces:**
- Consumes: Task 3 `CarStore`, `LogEntry`; `ManualTimeProvider` from the test support folder.
- Produces:
  - `record SavedFault(byte Unit, uint Code, DtcStatus Status)`; `record FaultSnapshot(long Id, DateTimeOffset SavedAt, IReadOnlyList<SavedFault> Faults)`
  - `interface IFaultSnapshotStore { Task<long> SaveAsync(IReadOnlyList<SavedFault> faults, CancellationToken ct); Task<IReadOnlyList<FaultSnapshot>> ListAsync(CancellationToken ct); Task<bool> DeleteAsync(long id, CancellationToken ct); Task<int> DeleteAllAsync(CancellationToken ct); Task<int> DeleteOlderThanAsync(TimeSpan age, CancellationToken ct); }`; `CarStore` implements it.
  - Tables `fault_snapshot(id, saved_at_utc)` and `fault_snapshot_item(snapshot_id → fault_snapshot ON DELETE CASCADE, unit, code, status)`.
  - Every save and delete also appends an audit entry (`LogStep.Snapshot`, action id `snapshots`) saying when, and how many units and codes. **Never the codes.**
  - `sealed record StoreSettings(int? SnapshotRetentionDays)` with `static StoreSettings Load(string dataDir)` and `void Save(string dataDir)` (`<dataDir>/settings.json`; a missing or unreadable file means `null`, i.e. retention off).
  - `static class SnapshotRetention { static Task<int> ApplyAsync(string dataDir, TimeProvider time, CancellationToken ct) }`: when retention is set, opens every `cars/*.sqlite` with `OpenExistingAsync` and calls `DeleteOlderThanAsync`; returns the count deleted.

- [ ] **Step 1: Write failing tests:** `Save_ThenList_ReturnsFaults`; `Delete_RemovesSnapshotAndItsItems` (no rows left in `fault_snapshot_item`); `DeleteAll_RemovesEverything`; `DeleteOlderThan_RemovesOnlyOlderOnes` (advance `ManualTimeProvider`); `Save_And_Delete_WriteAuditEntries_WithCountsButNoCodes` (no `Detail` contains the code's six hex digits, or its decimal value); `Connection_HasSecureDeleteOn` (`PRAGMA secure_delete` returns 1); `StoreSettings_RoundTrips`; `StoreSettings_MissingOrCorruptFile_MeansOff`; `Retention_Off_DeletesNothing`; `Retention_On_DeletesOldSnapshotsInEveryCarFile`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter "FaultSnapshotTests|StoreSettingsTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test tests/Diag.Services.Tests`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 5: Readings and the safety guard

**Files:**
- Create in `src/Diag.Services/Safety/`: `IgnitionState.cs`, `IBatteryVoltageSource.cs`, `IIgnitionStateSource.cs`, `SafetyLimits.cs`, `OwnerFact.cs`, `GuardResult.cs`, `SafetyGuard.cs`, `UnavailableReadings.cs`
- Test: `tests/Diag.Services.Tests/Safety/SafetyGuardTests.cs`

**Interfaces:**
- Produces:
  - `enum IgnitionState { Unknown, Off, OnEngineOff, EngineRunning }`
  - `interface IBatteryVoltageSource { ValueTask<double?> ReadVoltsAsync(CancellationToken ct); }` (`null` = cannot read); `interface IIgnitionStateSource { ValueTask<IgnitionState> ReadAsync(CancellationToken ct); }`
  - `record SafetyLimits(double ClearFaultsMinVolts = 12.0, double CbsResetMinVolts = 12.2)`
  - `record OwnerFact(string Key, string Question)`; `record GuardResult(IReadOnlyList<string> Refusals, IReadOnlyList<OwnerFact> FactsToConfirm, IReadOnlyList<string> Measured) { bool IsRefused => Refusals.Count > 0; }`
  - `sealed class SafetyGuard(IBatteryVoltageSource voltage, IIgnitionStateSource ignition) { Task<GuardResult> EvaluateAsync(double minVolts, CancellationToken ct); }`
  - `sealed class UnavailableReadings : IBatteryVoltageSource, IIgnitionStateSource` (voltage `null`, ignition `Unknown`); Task 8 adds `ICbsSource` to it.
- Exact texts: low voltage `Battery voltage is {v:0.0} V; at least {min:0.0} V is needed. Connect a battery charger and try again.`; engine running `The engine is running. Switch the engine off, keep the ignition on, and try again.`; ignition off `The ignition is off. Switch the ignition on (engine off) and try again.`; unreadable voltage → `OwnerFact("charger", "Can't read the battery voltage. Is a battery charger connected?")`; unknown ignition → `OwnerFact("ignition", "Can't tell the ignition state. Is the ignition on with the engine off?")`. `Measured` gets e.g. `Battery 12.6 V`, `Ignition on, engine off` for the log.

- [ ] **Step 1: Write failing tests** (fake sources): `Voltage_ExactlyAtMinimum_Passes` (12.0 for 12.0); `Voltage_JustBelow_IsRefused_WithExactText` (11.9 → text contains `Battery voltage is 11.9 V; at least 12.0 V is needed.`); `Voltage_NaNInfinityZeroNegative_AreTreatedAsUnreadable` (a theory over `double.NaN`, `+∞`, `0`, `-1` → one `charger` fact, no refusal); `Ignition_EngineRunning_IsRefused`; `Ignition_Off_IsRefused`; `Ignition_Unknown_AsksTheOwner`; `AllGood_NoRefusalsNoFacts_RecordsMeasured`; `UnavailableReadings_ReturnsNullAndUnknown`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter SafetyGuardTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test tests/Diag.Services.Tests`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 6: The gate: `GuardedActionRunner` and `WriteContext`

**Files:**
- Create in `src/Diag.Services/Safety/`: `IActionPrompt.cs`, `ActionSummary.cs`, `ActionContext.cs`, `WriteContext.cs`, `GuardedAction.cs`, `RunResult.cs`, `GuardedActionRunner.cs`
- Test: `tests/Diag.Services.Tests/Safety/GuardedActionRunnerTests.cs`, `NoBypassTests.cs`

**Interfaces:**
- Consumes: Tasks 1, 3, 5.
- Produces:
  - `record ActionSummary(string Title, IReadOnlyList<string> Lines, bool NothingToDo = false)`
  - `interface IActionPrompt { Task<bool> ConfirmAsync(ActionSummary summary, CancellationToken ct); Task<bool> ConfirmFactAsync(OwnerFact fact, CancellationToken ct); Task<bool> WaitForStepAsync(string instruction, CancellationToken ct); }`
  - `sealed class ActionContext { IActionPrompt Prompt { get; } Task LogAsync(LogStep step, string detail, byte? unit = null); }` (writes through the `ISessionLog` with the action id and clock; its constructor is `internal`)
  - `sealed class WriteContext { internal WriteContext(UdsClient client); Task ClearFaultsAsync(byte unit, CancellationToken ct); }` (the only caller of `ClearDiagnosticInformationAsync`)
  - `abstract class GuardedAction<TResult> { abstract string Id { get; } abstract double MinimumVolts(SafetyLimits limits); abstract Task<ActionSummary> PrepareAsync(ActionContext context, CancellationToken ct); abstract Task<TResult> ExecuteAsync(ActionContext context, WriteContext write, CancellationToken ct); }` (`PrepareAsync` is read-only)
  - `enum RunStatus { Completed, RefusedUnsafe, NotConfirmed, CouldNotRecord, Failed }`; `record RunResult<T>(RunStatus Status, T? Value, IReadOnlyList<string> Messages, bool RecordingFailed = false)`
  - `sealed class GuardedActionRunner(UdsClient client, SafetyGuard guard, SafetyLimits limits, IActionPrompt prompt, ISessionLog log, TimeProvider time) { Task<RunResult<T>> RunAsync<T>(GuardedAction<T> action, CancellationToken ct); }`
- Order inside `RunAsync` (spec §5.1): append a `PreCheck` entry (failure → `CouldNotRecord`, nothing else runs) → `guard.EvaluateAsync` → any refusal → `RefusedUnsafe` with the guard's messages → each `FactsToConfirm` through `ConfirmFactAsync`, a "no" → `NotConfirmed`, and the log records "owner confirmed, not measured" → `PrepareAsync` → log `Summary` → unless `NothingToDo`, `ConfirmAsync`, a "no" → `NotConfirmed` ("Nothing was changed.") → `ExecuteAsync` → log `Result`. An exception from `PrepareAsync` or `ExecuteAsync` gives `Failed` with the message. An `OperationCanceledException` during `ExecuteAsync` appends an `Interrupted` entry (with `CancellationToken.None`) and is rethrown. A failed log write after the action ran sets `RecordingFailed` and keeps the result.

- [ ] **Step 1: Write failing tests.** Runner (fake prompt that records calls, fake action that records whether `ExecuteAsync` ran, in-memory fake `ISessionLog`): `HappyPath_RunsInOrder_AndLogsEveryStep`; `LowVoltage_Refused_ActionNeverExecutes`; `EngineRunning_Refused`; `UnreadableVoltage_OwnerSaysNo_NotConfirmed_NoExecute`; `UnreadableVoltage_OwnerSaysYes_Runs_AndLogMentionsConfirmedNotMeasured`; `OwnerDeclinesSummary_NotConfirmed`; `NothingToDo_SkipsConfirmation_StillExecutes`; `LogThrowsAtStart_CouldNotRecord_NoExecute`; `PrepareThrows_Failed_NoExecute`; `ExecuteThrows_Failed_LogsResult`; `ExecuteCancelled_LogsInterrupted_AndRethrows`; `LogFailsAfterAction_RecordingFailedTrue_ResultKept`.
  `NoBypassTests` (find the repo root by walking up from `AppContext.BaseDirectory` to `Diag.slnx`): `UdsClient_PublicMethods_AreOnlyTheReadOnes` (reflection: the public instance methods of `UdsClient` are exactly `ReadDataByIdentifierAsync`, `ReadDtcsAsync`, `ReadVinAsync`; adding a public method fails the test and forces a review); `WriteMethodName_AppearsOnlyInAllowedFiles` (scan `src/**/*.cs`, skip `obj` and `bin`: `ClearDiagnosticInformationAsync` only in `UdsClient.cs` and `WriteContext.cs`, and `new WriteContext(` only in `WriteContext.cs` and `GuardedActionRunner.cs`).
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter "GuardedActionRunnerTests|NoBypassTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 7: Clean clear

**Files:**
- Create in `src/Diag.Services/ClearFaults/`: `ClearOptions.cs`, `ClearReport.cs`, `ClearClassifier.cs`, `ClearFaultsAction.cs`
- Test: `tests/Diag.Services.Tests/ClearFaults/ClearFaultsTests.cs`

**Interfaces:**
- Consumes: `HealthCheckService`, `HealthCheckOptions`, `HealthReport`, `FoundFault`, `ModuleStatus` (plan 02); `IFaultSnapshotStore`; `GuardedAction<T>`.
- Produces:
  - `record ClearOptions(TimeSpan SettleTime)` with a `Default` of 3 s
  - `enum ComebackKind { Persisted, New, BeforeUnknown }`
  - `record ClearedFault(byte Unit, FoundFault Fault)`; `record ReturnedFault(byte Unit, FoundFault Fault, ComebackKind Kind)`; `record UnitProblem(byte Unit, string Reason, IReadOnlyList<FoundFault> FaultsBefore)`
  - `record ClearReport(IReadOnlyList<ClearedFault> Cleared, IReadOnlyList<ReturnedFault> CameBack, IReadOnlyList<UnitProblem> DidNotRespond, bool NothingToClear)`
  - `static class ClearClassifier { static ClearReport Classify(HealthReport before, IReadOnlyDictionary<byte, string> clearFailures, HealthReport after); }`
  - `sealed class ClearFaultsAction(HealthCheckService health, HealthCheckOptions scan, IFaultSnapshotStore snapshots, ClearOptions options, TimeProvider time) : GuardedAction<ClearReport>`, id `clear-faults`, `MinimumVolts` = `limits.ClearFaultsMinVolts`, and `public const string ReadinessWarning = "Clearing can also reset the engine's emissions-readiness state and its recorded freeze-frame data, so the car may need a drive cycle before it reports \"ready\" again."` (the last line of every non-empty summary).
- **Decisions (mine, flagged to the owner):** the clear is sent only to units whose first read returned faults; a unit that couldn't be read is never written to, only reported. The saved fault list is written in `ExecuteAsync` right after the owner confirms and before the first `14`, so declined clears leave no saved list.
- Classification (identity is unit plus code; a changed status keeps the group and shows the new status):
  - Unit in the clear set: clear failed → `DidNotRespond` (reason = the message; all its earlier faults listed); clear accepted but re-read `NoReply` or `CouldNotRead` → `DidNotRespond` ("answered the clear but not the re-read; not confirmed cleared"); otherwise before-and-gone → `Cleared`, before-and-still-there → `CameBack/Persisted`, only-after → `CameBack/New`.
  - Unit not in the clear set: before `Ok`, after faults → `CameBack/New`; before `NoReply` or `CouldNotRead`, after faults → `CameBack/BeforeUnknown`; non-optional unit `NoReply` or `CouldNotRead` on both → `DidNotRespond`; optional ones are left out; `NotPresent` is ignored.
- `ExecuteAsync`: save the snapshot (a failure throws, so nothing is written) → `write.ClearFaultsAsync` per unit, one at a time, catching `UdsNegativeResponseException`, `TimeoutException`, `HsfzException` into `clearFailures`, logging an `Action` entry per unit with the unit address and no codes → `Task.Delay(options.SettleTime, time, ct)` → re-scan → classify → log a `Verification` entry with counts only. No faults: no snapshot, no clear, `NothingToClear = true`. The `PrepareAsync` summary lists, per unit, the pack titles for its faults.

- [ ] **Step 1: Write failing tests** (a helper that starts `VirtualGateway`, connects `EnetTransport` + `UdsClient`, builds the action and a `GuardedActionRunner` with fakes for prompt, log and snapshot store; `SettleTime = TimeSpan.Zero`): `Clear_TwoUnits_BothCleared_SnapshotSavedBeforeFirstClear`; `Clear_ReraisedCode_ReportedAsCameBackPersisted_WithPackExplanation`; `Clear_NewCodeAfterClear_CameBackNew`; `Clear_UnitRefusesClear_ReportedWithReason_OtherUnitsStillCleared`; `Clear_UnitSilentOnReRead_NotConfirmedCleared_NeverInCleared` (focus 1); `Clear_UnitUnreadableFirstThenAnswering_FaultsAreBeforeUnknown`; `Clear_NoFaults_NoPrompt_NoClearSent_NoSnapshot` (focus 5: `gateway.ClearedUnits` empty); `Clear_SnapshotSaveFails_NothingIsWritten`; `Clear_CancelledAfterFirstUnit_LogsInterrupted_SnapshotExists` (focus 4: a log hook cancels the token on the first per-unit `Action` entry; assert `OperationCanceledException`, one entry in `ClearedUnits`, an `Interrupted` entry); `Summary_EndsWithReadinessWarning`; `AuditLog_ContainsNoFaultCodes`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter ClearFaultsTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 8: Guided CBS reset

**Files:**
- Create in `src/Diag.Services/CbsReset/`: `CbsItem.cs`, `ICbsSource.cs`, `CbsResetReport.cs`, `GuidedCbsResetAction.cs`; modify `Safety/UnavailableReadings.cs`
- Test: `tests/Diag.Services.Tests/CbsReset/GuidedCbsResetTests.cs`

**Interfaces:**
- Produces:
  - `record CbsItem(string Name, int RemainingKm, int RemainingDays)`
  - `interface ICbsSource { ValueTask<IReadOnlyList<CbsItem>?> ReadAsync(CancellationToken ct); }` (`null` = cannot read); `UnavailableReadings` implements it too.
  - `enum CbsOutcome { ResetConfirmed, NotChanged, CouldNotConfirm, Cancelled }`; `record CbsResetReport(CbsOutcome Outcome, IReadOnlyList<CbsItem>? Before, IReadOnlyList<CbsItem>? After)`
  - `sealed class GuidedCbsResetAction(ICbsSource source, IReadOnlyList<string>? steps = null) : GuardedAction<CbsResetReport>`, id `cbs-reset`, minimum `limits.CbsResetMinVolts`, `public static IReadOnlyList<string> DefaultSteps` (generic, no model-specific claims: switch the ignition on with the engine off; open the service menu on the instrument cluster, see the owner's manual for the exact menu on your model; choose the service item to reset and confirm on the cluster; come back and say you're done).
- Flow: read before → `PrepareAsync` summary → `ExecuteAsync` shows each step with `context.Prompt.WaitForStepAsync` (a `false` answer → `Cancelled`) → read after. `ResetConfirmed` only when both reads worked and at least one item (matched by `Name`) has a larger `RemainingKm` or `RemainingDays`; both readable with nothing larger → `NotChanged`; either read `null` → `CouldNotConfirm`.

- [ ] **Step 1: Write failing tests:** `Reset_ValuesIncrease_Confirmed`; `Reset_ValuesUnchanged_NotChanged`; `Reset_SourceUnavailable_CouldNotConfirm_StepsStillShown`; `Reset_OwnerStopsAtStepTwo_Cancelled_NoAfterRead`; `Steps_ShownInOrder`; `MinimumVolts_Is12Point2`; `Reset_ThroughRunner_LowVoltage12Point1_Refused`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter GuidedCbsResetTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 9: CLI plumbing and `diag clear`

**Files:**
- Modify: `src/Diag.Cli/Program.cs`, `ServiceRegistration.cs`, `Shared/CliConsole.cs`, `Shared/ConnectionOptions.cs`, `Features/Scan/ScanCommand.cs`, `tests/Diag.Cli.Tests/Support/CliRunner.cs`, `ServiceRegistrationTests.cs`
- Create: `Shared/ConsolePrompt.cs`, `Shared/StoreOptions.cs`, `Shared/CarStoreOpener.cs`, `Shared/SimulatedVehicleState.cs`, `Shared/PackLoading.cs`, `Features/Clear/ClearCommand.cs`, `Features/Clear/ClearReportWriter.cs`
- Test: `tests/Diag.Cli.Tests/Features/Clear/ClearCommandTests.cs`

**Interfaces:**
- Produces:
  - `CliConsole(TextWriter Out, TextWriter Error, TextReader In)`; `Program.RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error)` (the old overload passes `Console.In`); `Program.ExitRefused = 5`.
  - `CliRunner.Run` gains an overload taking the input text first: `Run(string input, params string[] args)`.
  - `ConsolePrompt : IActionPrompt`: prints the summary title and lines, then `Continue? [y/N] `; facts as `{question} [y/N] `; steps as `Step {n}: {text}` then `Press Enter when done, or type q to stop.`; only `y` or `yes` (any case) is a "yes"; EOF counts as "no".
  - `StoreOptions` adds `--data-dir` (default `<LocalApplicationData>/Diag`); `ICarStoreOpener { Task<CarStore> OpenAsync(string dataDir, string vin, CancellationToken ct); }`.
  - `SimulatedVehicleState : IBatteryVoltageSource, IIgnitionStateSource, ICbsSource`: made-up test values (12.6 V, `OnEngineOff`; CBS item `Test item A`, 1500 km and 60 days before, 30000 km and 730 days after the owner's reset); hidden options on `ConnectionOptions`: `--sim-volts <double>` and `--sim-engine-running`; real cars get `UnavailableReadings`.
  - `PackLoading.TryLoadAsync(...)` extracted from `ScanCommand`: pack load, error printing, demo-pack refusal; the scan tests stay green.
  - `ClearCommand` options: `--probe-all`, `--pack`, connection options, `--data-dir`. Flow: pack check (before connecting) → connect → `ReadVinAsync` on the gateway (unreadable → exit 3 with `Couldn't read the VIN, so nothing was changed.`) → `SnapshotRetention.ApplyAsync` → open the car's store → run the action through `GuardedActionRunner` → write the report. Exit 0 when completed, 5 for `RefusedUnsafe`, `NotConfirmed`, `CouldNotRecord`, 3 for communication errors, 4 for pack errors. Refusal messages go to `Error`.
  - Report text: `Cleared: {n}`, `Came back: {n}`, `Did not respond: {n}`, one line per fault `  [came back] {unit name} · {code} · {title} ({active|stored})` (suffix ` (new)` for `New`, ` (state before unknown)` for `BeforeUnknown`), `  [no answer] {unit name}: {reason}`; when everything cleared and nothing came back: `All {n} fault codes were cleared and none came back.`; nothing found: `No fault codes were found, so nothing needed clearing.`; declined: `Nothing was changed.`

- [ ] **Step 1: Write failing tests** (temp `--data-dir` per test): `Clear_Sim_Confirmed_ClearsBothUnits_Exit0` (input `y`, output has `Cleared: 2`, `Came back: 0`, the readiness warning; a car file exists under `<data-dir>/cars` with one saved fault list, checked by listing it with `CarStore`); `Clear_Sim_Declined_NothingChanged_Exit5` (input `n`; `Nothing was changed.`; no saved list); `Clear_InputEnds_CountsAsNo_Exit5` (empty input, focus 3); `Clear_Sim_LowVoltage_Refused_Exit5` (`--sim-volts 11.5`, error contains `Battery voltage is 11.5 V; at least 12.0 V is needed.`); `Clear_Sim_ExactlyTwelveVolts_Allowed` (`--sim-volts 12.0`, input `y`); `Clear_Sim_EngineRunning_Refused_Exit5`; `Clear_DemoPackWithRealHost_Refused_Exit4`; `ServiceRegistration_ResolvesNewCommands`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Cli.Tests --filter "ClearCommandTests|ServiceRegistrationTests"`. Expected: FAIL.
- [ ] **Step 3: Implement**, register the new services and `ClearCommand` in `ServiceRegistration`, add `clear` to the root command.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 10: `diag cbs-reset`

**Files:**
- Create: `src/Diag.Cli/Features/CbsReset/CbsResetCommand.cs`; modify `Program.cs`, `ServiceRegistration.cs`, `Shared/ConnectionOptions.cs` (hidden `--sim-reset-fails`), `Shared/SimulatedVehicleState.cs`
- Test: `tests/Diag.Cli.Tests/Features/CbsReset/CbsResetCommandTests.cs`

**Interfaces:**
- Consumes: Task 8 types, Task 9 plumbing (same connect, VIN, store, runner path).
- Output: `ResetConfirmed` → `Service reminder reset confirmed: {Name} went from {before km} km / {days} days to {after km} km / {days} days.`; `NotChanged` → `The values did not change, so the reset is not confirmed. Try the steps again.`; `CouldNotConfirm` → `CBS reading is not available for this car yet, so I can't confirm the reset. The steps above are all you need to do on the car.`; `Cancelled` → `Stopped. Nothing was changed on the car.` Exit codes as in Task 9.

- [ ] **Step 1: Write failing tests:** `CbsReset_Sim_AllStepsDone_Confirmed_Exit0` (input: `y`, Enter for each step); `CbsReset_Sim_ResetFails_NotChanged` (`--sim-reset-fails`); `CbsReset_OwnerTypesQ_Cancelled`; `CbsReset_Sim_12Point1Volts_Refused_Exit5` (while the same voltage is accepted by `clear`); `CbsReset_UnavailableReading_StepsOnly` (a `ICbsSource` replaced by `UnavailableReadings` through the DI container in the test).
- [ ] **Step 2: Run** `dotnet test tests/Diag.Cli.Tests --filter CbsResetCommandTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 11: `diag snapshots`

**Files:**
- Create: `src/Diag.Cli/Features/Snapshots/SnapshotsCommand.cs`; modify `Program.cs`, `ServiceRegistration.cs`
- Test: `tests/Diag.Cli.Tests/Features/Snapshots/SnapshotsCommandTests.cs`

**Interfaces:**
- Consumes: Task 3 and 4 types. No car connection is needed: the commands read `<data-dir>/cars/*.sqlite` directly.
- Subcommands and output: `diag snapshots list`: per saved list `{FileKey}-{id}  {saved date, UTC}  {VIN masked as WBA…last4}  {units} units, {codes} codes`, or `No saved fault lists.`; `diag snapshots delete <id>` and `diag snapshots delete --all`, each asking `Delete … permanently? [y/N] `; `diag snapshots retention <days|off>`, which saves `StoreSettings` and prints `Saved fault lists older than {n} days will be deleted automatically.` or `Automatic deletion is off.` Retention is applied at the start of `snapshots` and `clear` commands (`SnapshotRetention.ApplyAsync`), and the deleted count is printed when it is above zero.

- [ ] **Step 1: Write failing tests:** `List_ShowsMaskedVin_AndCounts_NeverTheFullVin`; `List_Empty_SaysSo`; `Delete_ById_AfterConfirmation_RemovesIt`; `Delete_Declined_KeepsIt`; `DeleteAll_RemovesEveryList_InEveryCarFile`; `Delete_UnknownId_ErrorAndExit2`; `Retention_Set_SavedAndPrinted`; `Retention_Applied_OnNextCommand_DeletesOldLists` (an old saved list backdated in the file through `TimeProvider`/direct insert); `Retention_Off_DeletesNothing`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Cli.Tests --filter SnapshotsCommandTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 12: Docs and the deferred real-car checklist

**Files:**
- Create: `docs/notes/plan-03-real-car-checklist.md`
- Modify: `docs/superpowers/specs/2026-12-07-guarded-writes-and-clean-clear-design.md` (§5.2 step 1: say the fault list is saved right after the owner confirms and before the first `0x14`, not before the confirmation; add a §5.2 note that the clear is sent only to units that returned faults)

- [ ] **Step 1: Write the checklist** for when the owner is with a car, in this order: (a) `diag scan --probe-all` read-only to confirm the connection, (b) `diag clear` on the F36 with an engine-off, ignition-on car and a charger connected: expect the owner questions for voltage and ignition (readings are unavailable), the saved fault list, the three-group report, and `diag snapshots list`, (c) a second `diag clear` to see "nothing to clear", (d) `diag cbs-reset` steps-only, (e) the same on the G30, (f) a note on what to record for plan 05: which identifiers could read voltage, ignition state and CBS, each with a lawful source. State plainly that nothing here has been run on a car yet.
- [ ] **Step 2: Edit the spec** as listed (append a dated change note; don't rewrite earlier text).
- [ ] **Step 3: Run the whole suite:** `dotnet build Diag.slnx && dotnet test Diag.slnx`. Expected: all green; report the new test count.
- [ ] **Step 4: Checkpoint.** List every changed and created file for the owner, and update the ledger at `.superpowers/sdd/2026-12-07-03-guarded-writes-and-clean-clear/progress.md` (gitignored).

**End of plan:** one fresh reviewer (opus, no git; give it the file list) checks the whole change, as for plans 01 and 02.

**Layout note (2026-12-07, owner's choice during Task 11):** the Safety/ folder was split by job into `Safety/`, `Providers/` and `Actions/`; namespaces follow the folders. `ICbsSource` stays in `CbsReset/`. The SessionLog/ folder was split the same way into `SessionLog/` (the audit log contract), `Snapshots/` (saved fault lists and retention) and `Storage/` (the car file and the settings).
