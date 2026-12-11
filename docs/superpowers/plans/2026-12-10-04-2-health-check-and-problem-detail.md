# Health check report and Problem detail (plan 04-2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The "Run health check" button works end to end on the demo car (and on a real car): a scan with progress and Cancel, the Health check report (screen 03), the Problem detail (screen 04), Save report and Copy for mechanic, and the last-check record kept up to date.

**Architecture:** The report wording moves from the CLI into a shared class in `Diag.Services` so the CLI and the app print the same sentences. The shell gets a small navigation mechanism (go to a screen, go back). A `HealthCheckViewModel` runs `HealthCheckService` under the operation tracker and exposes rows for the view; a `ProblemDetailViewModel` shows one fault from the same report. File saving and the clipboard sit behind small interfaces (like `IDialogService`) so tests use fakes.

**Tech Stack:** .NET 10, Avalonia 12.2.1 (compiled bindings), CommunityToolkit.Mvvm, xUnit v3 + Avalonia.Headless, the existing simulator (demo car).

**Spec:** `docs/superpowers/specs/2026-12-08-desktop-app-design.md` (§5.1 screens 3 and 4, §5.2, §5.5, §5.6, §5.8). Design: `docs/design/DESIGN.md`, mockups `docs/design/screens/03-health-check-report-*.png` and `04-problem-detail-*.png`, skill `drivecheck-design`. Code map and risks: see "Where things are" below.

## Decisions I made (change any before we start)

1. **The app checks every address by default** (`ProbeAllAddresses: true`), with a progress bar and a Cancel button. The mockup says "34 control units checked in 48 seconds", and without this a scan can never say "all clear" (the engine's rule). Cost: about 40 to 50 s on a real car; the demo car should be fast. The CLI default stays as it is.
2. **Not shown, because the engine can't read them yet:** "seen N times", "First seen at", "Last seen at", car year/model/km. The Problem detail shows those three rows as "Not available yet". The report rows show "active now" or "stored" instead of "seen 3 times".
3. **Problems in the sidebar** opens the latest report (the same screen) once a report exists; before that it stays disabled with the note "Run a health check first". Health check opens the screen in its "ready to run" state when there is no report.
4. **"Try again" on a "No reply" row re-runs the whole check** (a one-unit retry can come later).
5. **Clear fault codes / Clear this code stay disabled** ("arrives with the clear flow") until plan 04-3. Everything else on the two screens works.
6. **One wording source:** the verdict and report sentences move to `Diag.Services` and both the CLI and the app use them. The one CLI-only sentence ("Run 'diag scan --probe-all'…") stays in the CLI through a parameter.
7. **Closing the window during a scan** asks first, with wording that fits a scan ("A check is in progress. Stop it and close?"); the existing clear wording stays for clears.
8. **A cancelled or failed scan shows no report and writes no last-check record**; the screen says what happened and offers Run again.

## Global Constraints

- **No git commands** (CLAUDE.md), including for subagents. No commit steps; each task ends by listing changed files.
- Clean-room; no BMW/ISTA branding or BMW-owned data. No new third-party packages (a new one needs a `third_party_licenses/` entry).
- UI work follows the `drivecheck-design` skill and `docs/design/DESIGN.md`: kit classes only (`primary`, `secondary`, `quiet`, `danger`, `compact`, `Border.card`, `Border.pill`), `Icon` keys from `Theme/Icons.axaml` (add new Lucide icons there with IconTests entries), `Space.*` spacing, `Brush.*` colours, no hex, no Opacity, no glyph icons, all text via `Strings.resx` (`res:Text` / `Text.Get`); compiled bindings need `x:DataType`.
- The full VIN never appears on screen, in saved or copied text, or in logs: use `AppSession.MaskedVin`.
- Never show "all clear" or "no problems" unless the engine's verdict says so (`Verdict.AllClear`): unknown means unknown. Undescribed codes show "Not yet described" and severity unknown.
- The app never writes to the car in this plan (no `WriteContext`, no write calls). The scan is read only.
- View models have no Avalonia types; views have no logic beyond glue. Layering: the app does not reference `Diag.Cli`.
- Existing tests stay green except the ones that assert "everything but Overview is disabled" and "Run health check is disabled"; update those deliberately.
- Tests run with `dotnet test`; the CLI's `ScanCommandTests` strings must stay byte-identical.

## Where things are (from the code map)

- Scan: `HealthCheckService(UdsClient, KnowledgePack, TimeProvider?)`, `RunAsync(HealthCheckOptions, IProgress<HealthCheckProgress>?, CancellationToken)` in `src/Diag.Services/HealthCheck/`; results `HealthReport`, `ModuleResult`, `FoundFault`, `Verdict`, `ModuleStatus`; `DtcRecord` in `Diag.Protocols/Uds`. The service reads one unit at a time on one connection: nothing else may use `session.Client` during a scan.
- Wording today lives only in `src/Diag.Cli/Features/Scan/ScanReportWriter.cs` (internal). Knowledge: `FoundFault.Info` is already the joined `FaultInfo?` (Title required; Meaning, Seriousness, Advice optional; Causes may be empty).
- Last check: `CarStore.SaveLastCheckAsync(LastCheck)`; nothing writes it after a scan yet. Overview reads it once in `LoadAsync`.
- App: `ShellViewModel` (single `Current`, no navigation yet), `ViewLocator` (`XxxViewModel` → `XxxView` in the same namespace), `ServiceRegistration` (per-session `Func<AppSession, X>` factories), `IOperationTracker.Begin(...)`, `IDialogService`, `AppSettings.ExpertMode`.
- Demo scan result: 4 units (gateway OK, engine computer `12A4B1` Soon, body computer `801C20` Info with title only, rear-seat unit optional and silent), verdict `CheckSoon`.

## Review Focus

1. **Cancel or disconnect during a scan:** no partial report shown as complete, no `LastCheck` written, the session isn't used after disposal, the busy state clears (Task 3).
2. **A report with undescribed codes, empty causes, or no advice:** nothing invented, sections hidden, wording "Not yet described" (Task 5).
3. **Long reports** (34+ units, many faults): the list scrolls, rows don't overlap at 1000 px, "Show all" works (Task 4).
4. **VIN leakage** into saved or copied text, screen text or logs (Task 6).
5. **A verdict that says all clear when units didn't answer** (Task 1 and 3).

---

### Task 1: Shared report wording

**Files:**
- Create: `src/Diag.Services/HealthCheck/HealthReportWording.cs`
- Modify: `src/Diag.Cli/Features/Scan/ScanReportWriter.cs` (becomes a thin printer), `src/Diag.Cli/Features/Clear/ClearReportWriter.cs` (use the shared "Not yet described" / unit-name helpers only)
- Test: `tests/Diag.Services.Tests/HealthCheck/HealthReportWordingTests.cs`; `tests/Diag.Cli.Tests/Features/Scan/ScanCommandTests.cs` must stay unchanged and green.

**Interfaces:**
- Produces (public static class `Diag.Services.HealthCheck.HealthReportWording`):
  `string VerdictSentence(HealthReport report, string? incompleteHint = null)`;
  `string UnitName(ModuleResult module)` ("Control unit 0xNN" when the pack doesn't name it);
  `string FaultTitle(FoundFault fault)` ("Not yet described" when `Info` is null);
  `string StateWord(DtcRecord dtc)` ("active" / "stored");
  `string SeverityLabel(Severity severity)` (lower case, as the CLI prints today);
  `string SilentAddressesLine(IReadOnlyList<byte> addresses)`;
  `string BuildPlainText(HealthReport report, string maskedVin, string? incompleteHint = null)` (the full text used by Save report: heading, time, counts, verdict, one block per fault, no-reply and couldn't-read units, silent addresses).
- All sentences are exactly the CLI's current English (the code map lists them); `incompleteHint` replaces only the CLI-specific tail "Run 'diag scan --probe-all' to check every unit." (CLI passes it; app passes none).

- [ ] **Step 1: Write failing tests** in `HealthReportWordingTests`: `VerdictSentence_AllSixVerdicts_UseTheCliWording` (build reports for AllClear, InfoOnly, Incomplete-complete, Incomplete-not-complete, CheckSoon, Unknown, StopDriving; assert the exact strings); `VerdictSentence_IncompleteWithHint_AppendsTheHint`; `FaultTitle_UndescribedCode_SaysNotYetDescribed`; `UnitName_UnnamedUnit_UsesHexAddress`; `BuildPlainText_NeverContainsTheFullVin` (pass a masked VIN, assert the raw VIN text is absent); `BuildPlainText_ListsNoReplyAndCouldNotReadUnits`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter HealthReportWordingTests`. Expected: FAIL (type missing).
- [ ] **Step 3: Implement** `HealthReportWording` by moving the strings and helpers out of `ScanReportWriter` unchanged; make `ScanReportWriter` call it (same line formats, same output).
- [ ] **Step 4: Run** `dotnet test tests/Diag.Services.Tests --filter HealthReportWordingTests` and `dotnet test tests/Diag.Cli.Tests`. Expected: PASS, with `ScanCommandTests` untouched.

Report changed files.

### Task 2: Navigation in the shell

**Files:**
- Modify: `src/Diag.App/Shell/ShellViewModel.cs`, `NavigationItem.cs` (only if needed), `src/Diag.App/Shell/MainWindow.axaml` (only if bindings change), `src/Diag.App/Resources/Strings.resx`, `src/Diag.App/Shell/CloseGuard.cs`
- Test: `tests/Diag.App.Tests/Shell/ShellViewModelTests.cs`, `MainWindowTests.cs`, `CloseGuardTests.cs`

**Interfaces:**
- Produces: `ShellViewModel.Navigate(ObservableObject screen, string? selectedKey = null)` (sets `Current`, optionally selects the matching sidebar item without recursing); `ShellViewModel.Back()` (returns to the previous screen when there is one); a public `INavigator` interface `{ void Navigate(ObservableObject screen, string? selectedKey = null); void Back(); }` implemented by `ShellViewModel` and passed to feature view models; selecting an enabled sidebar item switches `Current` to that screen (Overview and, once registered, Health check / Problems). Sidebar items keep their keys: `overview`, `health-check`, `problems`, `live-data`, `service`, `settings`.
- Consumes: the existing `IOperationTracker` (`Begin`, `IsBusy`).
- New strings: `Nav.RunCheckFirst` ("Run a health check first"), `Close.BusyCheck` ("A check is in progress. Closing now stops it. Stop and close?"). `IOperationTracker.Begin(string description)` already takes a description: store it (`CurrentDescription`) and let `CloseGuard` pick `Close.BusyCheck` when the description is "health check" and `Close.Busy` otherwise.

- [ ] **Step 1: Write failing tests**: `Navigate_SetsCurrentAndSelectsTheKeyedItem`; `Back_ReturnsToThePreviousScreen`; `Back_WithNoHistory_DoesNothing`; `SelectingAnEnabledItem_SwitchesCurrent` (use a stub screen registered for `overview`); `CloseGuard_DuringACheck_AsksTheCheckWording`; `CloseGuard_DuringAClear_StillAsksTheClearWording`.
- [ ] **Step 2: Run** `--filter "ShellViewModelTests|CloseGuardTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the navigation stack (a small history list, no more), `INavigator`, selection handling, and the tracker description plumbing. Keep the existing constructor parameters; add new ones consistently and update `SessionFixture.CreateShell`, `ShellViewModelTests` and any DI registration so `ServiceRegistrationTests` (ValidateOnBuild) still pass.
- [ ] **Step 4: Run** the filter, then the whole `Diag.App.Tests`. Expected: PASS.

Report changed files.

### Task 3: Health check view model

**Files:**
- Create: `src/Diag.App/Features/HealthCheck/HealthCheckViewModel.cs`, `ProblemRow.cs` (row records)
- Modify: `src/Diag.App/ServiceRegistration.cs` (per-session factory), `src/Diag.App/Shell/ShellViewModel.cs` (builds it per session, enables Health check, enables Problems once a report exists), `src/Diag.App/Features/Overview/OverviewViewModel.cs` (see Task 7), `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Features/HealthCheck/HealthCheckViewModelTests.cs`

**Interfaces:**
- Consumes: `AppSession`, `TimeProvider`, `IOperationTracker`, `INavigator`, `HealthReportWording`, `AppSettings.ExpertMode` (read at creation).
- Produces `public sealed partial class HealthCheckViewModel(AppSession session, TimeProvider time, IOperationTracker tracker, INavigator navigator) : ObservableObject` with:
  `HealthCheckState State` (`Ready`, `Running`, `Report`, `Cancelled`, `Failed`); `int Done`, `int Total`, `double Progress` (0 to 1); `string HeaderTitle`, `string HeaderSubtitle` (counts and duration, verdict sentence); `string TimeText`; stat tiles `UnitsOk`, `WithProblems`, `StopDriving`, `NoReply` (ints); `IReadOnlyList<ProblemRow> Rows` (faults ordered Stop, Unknown, Soon, Info, then No reply rows; each row: `Severity`, `PillText` ("Stop driving" / "Not yet described" / "Check soon" / "For information" / "No reply"), `Title`, `Subtitle` (unit, code, active or stored; for No reply: "Often normal if the option isn't fitted to your car" only for optional units), `IsFault`, `IsNoReply`, `Fault` reference); `IReadOnlyList<string> OkUnits` and `bool ShowAllOk`; commands `RunAsync`, `CancelCommand`, `ReCheckCommand`, `OpenProblemCommand(ProblemRow)`, `ExportCommand` (Task 6), `ClearFaultCodes` (disabled, note from Task 7 strings); `HealthReport? LastReport` (public read-only, used by Problems and Problem detail).
- `RunAsync` flow: `using var scope = tracker.Begin("health check")`; link `scope.Token` with a Cancel CTS; build `new HealthCheckService(session.Client, session.Pack, time)`; `RunAsync(new HealthCheckOptions(ProbeAllAddresses: true), progress, token)`; on success set `LastReport`, state `Report`, and `await session.Store.SaveLastCheckAsync(new LastCheck(report.StartedAt, report.Present.Count(), report.Modules.Sum(m => m.Faults.Count), report.Verdict), CancellationToken.None)`; on `OperationCanceledException` state `Cancelled` and NO last-check write; on any other exception state `Failed` with a plain message (cause, car is fine because the scan only reads, next step) and no write. Only one run at a time (the command is not executable while `Running`).

- [ ] **Step 1: Write failing tests** against the demo session (`SessionFixture.OpenDemoAsync`) and, where needed, a real-style fixture with a custom `VirtualCar`: `Run_OnDemoCar_ProducesTheFourUnitReport` (tiles 1 OK + gateway as the data says, rows: 2 faults in the order Soon then Info plus one No reply; header title "2 problems need attention" for two faults); `Run_SavesTheLastCheckRecord` (store read shows Units 4, Faults 2, CheckSoon); `Run_Cancelled_ShowsNoReportAndWritesNoLastCheck` (cancel mid-run using a transport that delays, or cancel the token after the first progress event); `Run_Failure_ShowsFailedWithSafeWording` (client throws); `Run_ReportsProgress` (Done increases up to Total); `Rows_AreOrderedBySeverityThenNoReply`; `Report_WithUndescribedCode_ShowsNotYetDescribedAndNeverAllClear`; `Run_WhileRunning_IsRejected`; `Run_AfterDisconnect_DoesNotWriteToTheStore` (dispose the session mid-run); `Header_WithNoFaultsAndEveryAddressChecked_SaysNoProblems` (only when the verdict is AllClear); `Header_Incomplete_NeverSaysNoProblemsFound`.
- [ ] **Step 2: Run** `--filter HealthCheckViewModelTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the view model and the registration (`Func<AppSession, HealthCheckViewModel>` factory; the shell creates one per session and keeps it so Problems can reopen the latest report). Add strings via `Text.Format` for counts and durations (singular and plural handled for "1 problem needs attention" / "2 problems need attention").
- [ ] **Step 4: Run** `--filter "HealthCheckViewModelTests|ServiceRegistrationTests|ShellViewModelTests"`, then the whole `Diag.App.Tests`. Expected: PASS.

Report changed files.

### Task 4: Health check view (screen 03)

**Files:**
- Create: `src/Diag.App/Features/HealthCheck/HealthCheckView.axaml`, `HealthCheckView.axaml.cs`
- Modify: `src/Diag.App/Theme/Icons.axaml` (new Lucide icons: `CircleCheck`, `OctagonAlert`, `WifiOff`, `ChevronRight`, `Download`, `RefreshCw`, `ArrowLeft`, `Copy`), `tests/Diag.App.Tests/Theme/IconTests.cs`, `Strings.resx`
- Test: `tests/Diag.App.Tests/Features/HealthCheck/HealthCheckViewTests.cs`

**Interfaces:**
- Consumes: `HealthCheckViewModel` (Task 3). Layout follows `docs/design/screens/03-health-check-report-light.png` and `-dark.png`: eyebrow "HEALTH CHECK · TODAY 14:32", title, subtitle, header buttons (secondary `Save report` with `Download`, disabled `Clear fault codes` with `Eraser`, primary look per kit), four stat tiles (icon, number, label), the grouped rows card with pills (`Border.pill` plus `warn`/`info`/`stop`/neutral classes), chevron rows that open the Problem detail, "Try again" quiet button on No reply rows, and the collapsed "N control units with no problems · Show all" card. Other states in the same view: `Ready` (hero card with a primary "Run health check" button and one sentence), `Running` (progress bar with "Checking unit N of M", secondary Cancel), `Cancelled` and `Failed` (message card with a primary "Run again").

- [ ] **Step 1: Write failing tests** (render in Light and Dark): `Ready_ShowsRunButtonPrimaryWithPlayIcon`; `Running_ShowsProgressAndCancel`; `Report_ShowsFourTilesAndRowsInOrder`; `Report_RowsUsePillClassesPerSeverity`; `Report_NoReplyRow_ShowsTryAgainQuietButton`; `Report_ShowAll_ExpandsTheOkUnits`; `Report_With40Rows_Scrolls_AndDoesNotOverlapAt1000px`; `Cancelled_And_Failed_ShowRunAgain`; `Header_ClearFaultCodesButtonIsDisabled`; plus the icon keys in IconTests.
- [ ] **Step 2: Run** `--filter "HealthCheckViewTests|IconTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the view with kit classes and `Space.*`; add the icons from the real Lucide sources (same conversion rules as the existing icons: one path string per icon, leading relative `m` made absolute).
- [ ] **Step 4: Run** the filter, the whole app tests, then render the view headlessly (as the earlier reviews did) and compare with the PNGs.

Report changed files.

### Task 5: Problem detail (screen 04)

**Files:**
- Create: `src/Diag.App/Features/Problems/ProblemDetailViewModel.cs`, `ProblemDetailView.axaml`, `ProblemDetailView.axaml.cs`
- Modify: `Strings.resx`
- Test: `tests/Diag.App.Tests/Features/Problems/ProblemDetailViewModelTests.cs`, `ProblemDetailViewTests.cs`

**Interfaces:**
- Produces `ProblemDetailViewModel(ProblemRow row, ModuleResult module, string maskedVin, bool expertMode, INavigator navigator, IClipboardService clipboard)` (clipboard interface from Task 6; use a minimal stub interface now and complete it in Task 6): `PillText`, `Severity`, `Title`, `ReportedBy` ("Reported by the engine computer · code 12A4B1"), `Seriousness` (null when absent), `Meaning`, `Causes` (list, empty hides the section), `Advice`, mechanic panel rows `Code`, `ControlUnit` ("Engine (DDE) · 0x12" from the pack name and address), `Status` ("Active now" / "Stored"), `RawStatus` (hex byte, shown only when `expertMode`), `TimesSeen`/`FirstSeen`/`LastSeen` each "Not available yet", commands `BackCommand` (navigator.Back), `CopyForMechanicCommand` (copies plain text without the full VIN), `ClearThisCode` (disabled with a note).
- Undescribed code: title "Not yet described", pill "Not yet described", sections Meaning/Causes/Advice/Seriousness hidden, one short plain sentence that the code isn't known yet and that the mechanic panel can be copied.

- [ ] **Step 1: Write failing tests**: view model: `Detail_ForDescribedFault_FillsAllSections`; `Detail_WithOnlyATitle_HidesTheEmptySections` (the demo body-computer fault); `Detail_UndescribedCode_SaysNotYetDescribed`; `Detail_RawStatus_OnlyInExpertMode`; `Detail_NeverContainsTheFullVin`; `Back_ReturnsToTheReport`; view: `View_RendersAllSectionsLightAndDark`, `View_CopyForMechanicIsSecondaryWithCopyIcon`, `View_ClearThisCodeIsDisabledWithItsNote`, `View_LongCausesAt1000px_Wrap`.
- [ ] **Step 2: Run** `--filter "ProblemDetail"`. Expected: FAIL.
- [ ] **Step 3: Implement** the view model, the view (layout per `04-problem-detail-*.png`, using kit classes, `Border.card`, `Border.pill`) and `OpenProblemCommand` on `HealthCheckViewModel` (navigates with `selectedKey: "problems"`).
- [ ] **Step 4: Run** the filter and the whole app tests; render headlessly and compare with the PNGs.

Report changed files.

### Task 6: Save report and Copy for mechanic

**Files:**
- Create: `src/Diag.App/Shell/IFileSaver.cs`, `src/Diag.App/Shell/IClipboardService.cs`, window-bound implementations (`WindowFileSaver`, `WindowClipboardService`) next to `WindowDialogService`
- Modify: `src/Diag.App/Shell/MainWindow.axaml.cs` (creates them like the dialog service), `ServiceRegistration.cs`, `HealthCheckViewModel.cs` (`ExportCommand`), `ProblemDetailViewModel.cs`, `Strings.resx`
- Test: `tests/Diag.App.Tests/Features/HealthCheck/ReportExportTests.cs`; fakes in `tests/Diag.App.Tests/Support/`

**Interfaces:**
- `interface IFileSaver { Task<bool> SaveTextAsync(string suggestedName, string text, CancellationToken ct = default); }` (false when the owner cancels the picker); `interface IClipboardService { Task SetTextAsync(string text, CancellationToken ct = default); }`. Implementations use `TopLevel.GetTopLevel(window)` `StorageProvider.SaveFilePickerAsync` and `Clipboard.SetTextAsync`; verify the exact Avalonia 12.2.1 signatures before coding. Suggested file name: `DriveCheck report 2026-12-10 1432.txt` (date and time of the check, no VIN).
- `HealthCheckViewModel.ExportCommand` saves `HealthReportWording.BuildPlainText(report, session.MaskedVin)` and shows a short confirmation line ("Saved") or nothing if cancelled; Copy for mechanic on the detail copies a short text with the code, unit name and address, status, title, meaning if known, and the masked VIN.

- [ ] **Step 1: Write failing tests with fakes**: `Export_SavesThePlainTextWithMaskedVinAndANameWithoutVin`; `Export_WhenThePickerIsCancelled_ShowsNothingAndDoesNotThrow`; `Export_WhenTheFileWriteFails_ShowsAPlainMessage` (fake throws IOException); `CopyForMechanic_CopiesTheCodeUnitStatusAndMaskedVin`; `Export_IsDisabledWhileNoReportExists`.
- [ ] **Step 2: Run** `--filter ReportExportTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the two interfaces, the window-bound classes (not unit tested beyond construction), the registration (the shell/main window supplies them; keep `ServiceRegistrationTests` green), and the command wiring.
- [ ] **Step 4: Run** the filter and the whole app tests.

Report changed files.

### Task 7: Overview wiring, sidebar and end-to-end

**Files:**
- Modify: `src/Diag.App/Features/Overview/OverviewViewModel.cs`, `OverviewView.axaml` (bind a command on the Run button), `src/Diag.App/Shell/ShellViewModel.cs`, `Strings.resx`, the tests listed under Risks in this plan
- Test: `tests/Diag.App.Tests/Features/Overview/*`, `tests/Diag.App.Tests/Shell/*`, `tests/Diag.App.Tests/EndToEndTests.cs`

**Interfaces:**
- `OverviewViewModel` gains `RunHealthCheckCommand` (navigates to Health check and starts the run) and reloads its last-check text when a scan finishes (`HealthCheckViewModel` raises `ReportCompleted`; the shell calls `Overview.LoadAsync()` again). The other three quick actions stay disabled. After connect: sidebar items Overview and Health check enabled; Problems enabled only once `HealthCheckViewModel.LastReport` exists (note `Nav.RunCheckFirst`); Live data, Service, Settings stay disabled with their existing notes.
- Updated assertions (deliberately): `ShellViewModelTests` enablement lists, `MainWindowTests` item states, `OverviewViewModelTests` and `OverviewViewTests` for the Run button (enabled, primary, Play icon, still the same look) while Clear/Reset/Battery stay disabled.

- [ ] **Step 1: Write failing tests**: `Overview_RunHealthCheck_NavigatesToHealthCheckAndStarts`; `AfterAScan_OverviewShowsTheNewLastCheckAndProblemCount`; `Sidebar_ProblemsIsDisabledUntilAReportExists_ThenOpensTheReport`; `EndToEnd_Demo_RunCheck_OpenProblem_Back_Export` (demo car through the real shell with fakes for saver and clipboard: run, see the two faults, open `12A4B1`, see "Check soon" and the causes, Back, Save report text contains no full VIN); `Disconnect_DuringAScan_CancelsItAndReturnsToConnect`.
- [ ] **Step 2: Run** `--filter "Overview|ShellViewModelTests|MainWindowTests|EndToEndTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the wiring and update the listed existing tests.
- [ ] **Step 4: Run** the whole solution `dotnet test`. Expected: all green.

Report changed files.

### Task 8: Final check and the real window

**Files:** `docs/notes/app-run-notes.md` (update the "what works" / "still off" lists and add a first-real-car checklist line for the health check), `docs/design/DESIGN.md` (screens 03 and 04 marked built).

- [ ] **Step 1: Run** `dotnet test` (all projects) and `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json`. Expected: green, exit 0.
- [ ] **Step 2: Render** the Health check (ready, running, report, cancelled), Problem detail (described and title-only fault) and the Problems sidebar state, in Light and Dark at 1280x800 and 1000x640 through the headless renderer; compare with `docs/design/screens/03-*` and `04-*`; list differences.
- [ ] **Step 3: Sweep:** no hex colours, glyph icons, unclassed buttons or literal user text in the new views; no `WriteContext` or write call in `src/Diag.App` (the existing no-bypass test must still pass).
- [ ] **Step 4: Run the app** (`dotnet run --project src/Diag.App`), start the demo car, press Run health check and walk through report, detail, back, save, copy; report anything that looks or behaves differently.
- [ ] **Step 5: List every changed file** for the owner.

---

## Self-review

- **Spec coverage:** §5.1 screen 3 (Task 3, 4), screen 4 (Task 5), Save report and Copy for mechanic (Task 6), last-check record (Task 3), single wording (Task 1), tracker and close wording (Task 2), demo and real behaviour (Tasks 3, 7). "Times seen / first / last seen" and car model/km are explicitly "not available yet" per the spec. Screen 5 and 6 (Clear flow) are plan 04-3.
- **Names:** `INavigator`, `HealthReportWording`, `HealthCheckViewModel`, `ProblemRow`, `ProblemDetailViewModel`, `IFileSaver`, `IClipboardService` are used the same way in every task.
- **Proportion:** tasks give signatures, strings and test names; bodies are left to the builder.
- **Open for the builder:** the exact Avalonia 12.2.1 storage and clipboard calls, how the cancel test delays the simulator, and the row template details.
