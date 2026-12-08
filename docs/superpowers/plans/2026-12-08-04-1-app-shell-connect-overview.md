# Plan 04-1: App Shell, Theme, Connect and Overview Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A macOS desktop app (`Diag.App`) that opens, shows the approved look in light and dark, connects to a car (or the demo car), and shows the Overview screen, all tested on the simulator.

**Architecture:**
- First the connection, demo and pack-loading code moves out of the CLI into libraries, so the CLI and the app share it.
- `Diag.App` is one Avalonia project with a folder per screen (`Shell/`, `Theme/`, `Shared/`, `Features/Connect/`, `Features/Overview/`, `Features/Settings/`), a view model per screen free of Avalonia types, and views that only bind.
- The gate gets one small addition (`ShowChecksAsync`) that later screens use; nothing in this plan changes the car.

**Tech Stack:** .NET 10, **Avalonia 12.2.1** (owner's choice, 2026-12-08), CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.DependencyInjection 10.0.13 (as the CLI), Avalonia.Fonts.Inter 12.2.1. App tests: **xUnit v3 (xunit.v3 3.2.2) + Avalonia.Headless.XUnit 12.2.1** (checked: it needs xUnit v3 and runs under `dotnet test`; the other test projects stay on xUnit 2.9.3).

**Spec:** `docs/superpowers/specs/2026-12-08-desktop-app-design.md` (approved 2026-12-08). Also `docs/superpowers/specs/2026-12-07-guarded-writes-and-clean-clear-design.md` and the MVP spec §3, §5, §6a.

**Plan series:** 01 ENET → 02 packs → 03 guarded writes → **04-1 shell, theme, Connect, Overview (this plan)** → 04-2 health check report and problem detail → 04-3 clear flow and service → 04-4 settings, saved lists, trace export, polish → 05 content pass.

## Global Constraints

- **No git commands.** Each task ends with a checkpoint (build and tests green, files listed), not a commit (`CLAUDE.md`).
- **macOS only.** Windows is neither tested nor packaged in this work; code stays cross-platform.
- **Dependencies:** the app references `Diag.Services`, `Diag.Knowledge`, `Diag.Protocols`, `Diag.Transports` and `Diag.Simulator`. It never references `Diag.Cli`. Nothing references the app.
- **No write path outside the gate.** The app creates no `WriteContext` and calls no write method. This plan adds no action that changes the car.
- **Unknown means unknown.** Where the engine can't read something on a real car, the screen says "not available for this car yet". Demo values are made up and always under a DEMO banner. The full VIN is never shown on screen (masked `WBA…0001`).
- **UI text** lives in language-keyed resources (English now); no literal user text in views or view models.
- **No BMW branding.** Working name DriveCheck; no logos, roundel, or the words "BMW"/"ISTA" in the product's UI or branding. The footer notice: "Independent software. Not affiliated with any car maker."
- **Build:** `net10.0`, `TreatWarningsAsErrors`; an Avalonia analyzer warning that can't be fixed is suppressed in the app project with a comment saying why.
- **Layout:** concern folders in libraries, feature folders in the app, tests mirror the source folders, no catch-all folders (owner's preference). Namespaces follow folders.
- **Licences:** each new package gets a `third_party_licenses/<Package>.LICENSE` (copy the licence file shipped in the package).
- **The mockups are only in `docs/design/drivecheck.fig`.** Views are built from the exports of Task 2, never from an invented palette.

## Review Focus

1. **Window closed while an operation runs.** The close guard asks first and only closes on "yes"; with nothing running it closes without asking. (Task 11)
2. **No car found, or the macOS local-network permission is missing.** Search ends in the "No car found" state with the three plain hints, never a crash or a frozen window; it can be repeated and cancelled. (Task 9)
3. **The full VIN leaking onto a screen.** Every text a view model exposes shows the VIN masked. (Tasks 8, 9, 10)
4. **A missing, corrupt or out-of-range `app-settings.json`.** The app starts with defaults for the bad fields; it never crashes and never accepts a voltage limit outside 11.0–14.5 V. (Task 7)
5. **Demo and real data mixing.** The demo session writes only to the `demo` folder and shows DEMO; a real session never uses the demo readings or the demo pack. (Task 8)

## File Structure

```
src/Diag.Services/Connection/   CarConnector.cs (CarTarget, CarConnection, CarConnector), DiagSessionFactory.cs, CommunicationErrors.cs, VinFormat.cs
src/Diag.Services/Demo/         SimulatedCar.cs, SimulatedVehicleState.cs
src/Diag.Services/Storage/      CarStoreOpener.cs, DataFolders.cs, LastCheck.cs, CarStore.LastCheck.cs
src/Diag.Services/Actions/      IActionPrompt.cs, GuardedActionRunner.cs (modified)
src/Diag.Knowledge/Loading/     KnowledgePackSource.cs
src/Diag.App/
  Diag.App.csproj  Program.cs  App.axaml  App.axaml.cs  ServiceRegistration.cs
  Resources/      Strings.resx, Text.cs
  Theme/          Tokens.Light.axaml, Tokens.Dark.axaml, Styles.axaml, ThemeChoice.cs, ThemeService.cs
  Shell/          MainWindow.axaml(.cs), ShellViewModel.cs, NavigationItem.cs, CloseGuard.cs, IDialogService.cs, IOperationTracker.cs, ViewLocator.cs
  Shared/         (Card, Pill and similar small controls as the screens need them)
  Session/        AppSession.cs, SessionOpener.cs
  Features/Connect/   ConnectView.axaml(.cs), ConnectViewModel.cs, ICarFinder.cs, IAdapterDetector.cs
  Features/Overview/  OverviewView.axaml(.cs), OverviewViewModel.cs
  Features/Settings/  AppSettings.cs, AppSettingsStore.cs
tests/Diag.App.Tests/   mirrors Diag.App; Support/ holds fakes and the headless test app
docs/design/            screens/*.png, tokens.json, tokens.md   (Task 2)
```

---

### Task 1: Move the shared connection, demo and pack code out of the CLI

**Files:**
- Move (make public, change namespace, keep names): `src/Diag.Cli/Shared/CarConnector.cs` → `src/Diag.Services/Connection/CarConnector.cs` (`CarTarget`, `CarConnection`, `CarConnector`); `DiagSessionFactory.cs` → `src/Diag.Services/Connection/` (`IDiagSessionFactory`, `DiagSession`, `EnetSessionFactory`); `CommunicationErrors` (from `ConnectionOptions.cs`) → `src/Diag.Services/Connection/CommunicationErrors.cs`; `SimulatedCar.cs` and `SimulatedVehicleState.cs` → `src/Diag.Services/Demo/`; `CarStoreOpener.cs` (`ICarStoreOpener`, `CarStoreOpener`) → `src/Diag.Services/Storage/`; `KnowledgePackSource.cs` (`IKnowledgePackSource`, `KnowledgePackSource`) → `src/Diag.Knowledge/Loading/`.
- Create: `src/Diag.Services/Connection/VinFormat.cs`, `src/Diag.Services/Storage/DataFolders.cs`
- Modify: `src/Diag.Services/Diag.Services.csproj` (project references to `Diag.Transports` and `Diag.Simulator`), CLI files that used the moved types (`using` changes), `src/Diag.Cli/Shared/StoreOptions.cs` (default folder from `DataFolders.Default()`), `src/Diag.Cli/Shared/SavedListText.cs` (`MaskVin` delegates to `VinFormat.Mask`), `tests/Diag.Cli.Tests/ServiceRegistrationTests.cs`
- Test: `tests/Diag.Services.Tests/Connection/VinFormatTests.cs`, `tests/Diag.Services.Tests/Storage/DataFoldersTests.cs`

**Interfaces:**
- Produces:
  - `public static class VinFormat { public static string Mask(string vin) }`: `WBA…1234` (first 3, `…`, last 4); a VIN of 7 characters or fewer is returned unchanged.
  - `public static class DataFolders { public static string Default(); public static string Demo(string dataDir) }`: `Default()` is `<LocalApplicationData>/Diag`; `Demo(dir)` is `<dir>/demo`.
  - All moved types keep their members and become `public`. `CommunicationErrors.IsCommunicationError(Exception)` stays as is.

- [ ] **Step 1: Write the failing tests.** `VinFormatTests`: `Mask_Full17CharVin_ShowsFirst3AndLast4` (`WBA00000000000001` → `WBA…0001`); `Mask_ShortValue_IsReturnedUnchanged` (`ABC1234` → `ABC1234`); `Mask_NeverContainsTheMiddleOfTheVin` (the middle 10 characters don't appear). `DataFoldersTests`: `Default_EndsWithDiagInsideTheUserDataFolder` (equals `Path.Combine(Environment.GetFolderPath(SpecialFolder.LocalApplicationData), "Diag")`); `Demo_IsASubfolderNamedDemo` (`Demo("/x")` == `/x/demo`, and differs from the input).
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter "VinFormatTests|DataFoldersTests"`. Expected: FAIL (types missing).
- [ ] **Step 3: Implement** `VinFormat` and `DataFolders`.
- [ ] **Step 4: Move the files** listed above (plain file moves, no git), update namespaces to `Diag.Services.Connection`, `Diag.Services.Demo`, `Diag.Services.Storage`, `Diag.Knowledge.Loading`, make the types public, add the two project references to `Diag.Services.csproj`, fix the CLI's `using` lines, and make `StoreOptions` and `SavedListText` use the new helpers. The compiler guides this step.
- [ ] **Step 5: Run** `dotnet build Diag.slnx && dotnet test Diag.slnx`. Expected: build clean; all previous 275 tests plus the 5 new ones pass (280). No CLI output changes.
- [ ] **Step 6: Checkpoint.** List the files moved and changed.

---

### Task 2: Export the mockups and design tokens

**Files:**
- Create: `docs/design/screens/<NN>-<name>-<light|dark>.png` (8 screens × 2 themes), `docs/design/tokens.json`, `docs/design/tokens.md`

**Interfaces:**
- Produces: `docs/design/tokens.json` with: `colors` (names `bg, surface, border, text, muted, accent, accentSoft, onAccent, ok, okSoft, warn, warnSoft, stop, stopSoft`, each with `light` and `dark` hex values), `spacing` (the scale used), `radius`, `typography` (family, sizes and weights for heading, body, small, caption). `tokens.md` is a short human-readable table of the same values and which mockup frames they came from. Task 6 builds the theme from this file.

- [ ] **Step 1: Check the OpenPencil MCP** (`list_documents`). If `drivecheck.fig` isn't open, **ask the owner to open `docs/design/drivecheck.fig` in OpenPencil** and wait. (This is the one step in this plan that needs the owner.)
- [ ] **Step 2: Export** one PNG per screen and theme with `export_image`, named by screen order from the mockup (Connect, Overview, Health check, Problem detail, Before we clear, After clear, Service, Settings).
- [ ] **Step 3: Extract the tokens** (`design_to_tokens`, `analyze_colors`, `analyze_typography`, `analyze_spacing`; the variables `Color/bg … Color/stopSoft` exist in the file) into `tokens.json` and write `tokens.md`.
- [ ] **Step 4: Verify** every colour name above has a light and a dark value, every value is a 6-digit hex, and the 16 PNGs exist and are non-empty. Expected: all true.
- [ ] **Step 5: If OpenPencil can't be reached** and the owner isn't available, stop and say so. Do not invent a palette.
- [ ] **Step 6: Checkpoint.**

---

### Task 3: The gate shows its check results to the prompt

**Files:**
- Modify: `src/Diag.Services/Actions/IActionPrompt.cs`, `src/Diag.Services/Actions/GuardedActionRunner.cs`, `src/Diag.Cli/Shared/ConsolePrompt.cs`, `tests/Diag.Services.Tests/Support/FakePrompt.cs`
- Test: `tests/Diag.Services.Tests/Actions/GuardedActionRunnerTests.cs`

**Interfaces:**
- Produces: `IActionPrompt.ShowChecksAsync(GuardResult check, CancellationToken ct)` returning `Task`. The runner calls it once per run, right after the guard has been evaluated and its "Measured" line logged, **before** any refusal is returned and before any owner question. `ConsolePrompt` implements it as a no-op, so CLI output is unchanged. `FakePrompt` gains `List<GuardResult> ChecksShown` (not added to `Asked`).

- [ ] **Step 1: Write the failing tests** in `GuardedActionRunnerTests`: `ShowChecks_IsCalledOnceWithTheGuardResult` (happy path: `ChecksShown` has one entry whose `Measured` contains `Battery 12.6 V`); `ShowChecks_IsCalledBeforeARefusal` (voltage 11.0: status `RefusedUnsafe`, `ChecksShown` has one entry with one refusal); `ShowChecks_IsCalledBeforeTheOwnerQuestions` (voltage unreadable: `ChecksShown` has one entry listing the `charger` fact, and the fake records that it was called before `fact:charger`).
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter GuardedActionRunnerTests`. Expected: FAIL (compile: member missing).
- [ ] **Step 3: Implement** the interface member, the runner call, the no-op in `ConsolePrompt` and the recording in `FakePrompt`.
- [ ] **Step 4: Run** `dotnet build Diag.slnx && dotnet test Diag.slnx`. Expected: all green (no CLI test changes).
- [ ] **Step 5: Checkpoint.**

---

### Task 4: The "last check" record

**Files:**
- Create: `src/Diag.Services/Storage/LastCheck.cs`, `src/Diag.Services/Storage/CarStore.LastCheck.cs`
- Modify: `src/Diag.Services/Storage/CarStore.cs` (schema)
- Test: `tests/Diag.Services.Tests/Storage/LastCheckTests.cs`

**Interfaces:**
- Consumes: `CarStore` (plan 03), `Verdict` (`Diag.Services.HealthCheck.Model`).
- Produces: `public sealed record LastCheck(DateTimeOffset At, int Units, int Faults, Verdict Verdict)`; on `CarStore`: `Task SaveLastCheckAsync(LastCheck check, CancellationToken ct)` and `Task<LastCheck?> ReadLastCheckAsync(CancellationToken ct)`. Table `last_check` holds at most one row (`id` fixed at 1); saving replaces it. It is not an audit entry and holds no fault codes.

- [ ] **Step 1: Write the failing tests:** `ReadLastCheck_NothingSaved_ReturnsNull`; `SaveThenRead_RoundTripsAllFields`; `Save_Twice_KeepsOnlyTheNewest`; `LastCheck_SurvivesReopeningTheFile`; `OldCarFileWithoutTheTable_StillOpens` (create the file, drop the table with a raw connection, reopen: no exception, read returns null).
- [ ] **Step 2: Run** `dotnet test tests/Diag.Services.Tests --filter LastCheckTests`. Expected: FAIL.
- [ ] **Step 3: Implement** (`CREATE TABLE IF NOT EXISTS` in the schema, so existing files upgrade on open; store `Verdict` by name).
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 5: App project scaffold, test project, text resources

**Files:**
- Create: `src/Diag.App/Diag.App.csproj`, `Program.cs`, `App.axaml`, `App.axaml.cs`, `ServiceRegistration.cs`, `Resources/Strings.resx`, `Resources/Text.cs`, `Shell/ViewLocator.cs`; `tests/Diag.App.Tests/Diag.App.Tests.csproj`, `Support/TestApp.cs`, `StartupTests.cs`, `Resources/TextTests.cs`; `third_party_licenses/Avalonia.LICENSE`, `CommunityToolkit.Mvvm.LICENSE`, `Avalonia.Fonts.Inter.LICENSE`
- Modify: `Diag.slnx` (add both projects)

**Interfaces:**
- Produces:
  - `Diag.App.csproj`: `OutputType` WinExe, `net10.0`, packages as in the Tech Stack line plus `Avalonia.Desktop` and `Avalonia.Themes.Fluent` 12.2.1; compiled bindings on by default; links `..\..\knowledge\**\*` as `knowledge/**` content (as the CLI does); `InternalsVisibleTo Diag.App.Tests`.
  - `public static class Program { public static AppBuilder BuildAvaloniaApp(); public static int Main(string[] args) }` (platform detect, Inter font, trace logging).
  - `public static class Text { public static string Get(string key); public static string Format(string key, params object[] args) }` reading `Strings.resx`; an unknown key returns `"[" + key + "]"` and never throws.
  - `ServiceRegistration.AddDiagApp(this IServiceCollection services, string dataDir)` registers everything the app needs (extended by later tasks).
  - `public sealed class TextExtension : MarkupExtension` in `Resources/` (`{res:Text Some.Key}` in XAML) returns `Text.Get(key)`; every screen reads its text this way, and the key-existence test scans for `{res:Text`.
  - `ViewLocator` maps `FooViewModel` to `FooView` by naming convention inside `Diag.App.Features.*` and `Shell`; an unmapped view model shows its type name (visible, not a crash).
  - `tests/Diag.App.Tests`: `OutputType` Exe, xunit.v3 3.2.2, xunit.runner.visualstudio 3.1.4, Microsoft.NET.Test.Sdk 17.14.1, Avalonia.Headless.XUnit 12.2.1; `[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]`; references `Diag.App` and `Diag.Simulator`.

- [ ] **Step 1: Write the failing tests:** `StartupTests.App_StartsHeadless_AndTheMainWindowOpens` (`[AvaloniaFact]`: build the container with a temp data folder, create the main window, show it, assert it is visible and its title is `Text.Get("App.Title")`, which is "DriveCheck"); `TextTests.KnownKey_ReturnsTheEnglishText`, `TextTests.UnknownKey_ReturnsTheKeyInBrackets_AndDoesNotThrow`, `TextTests.Format_FillsPlaceholders`, `TextTests.EveryKeyUsedInAxamlExistsInTheResources` (scan `src/Diag.App/**/*.axaml` for `{res:Text <key>}` and assert each key is in `Strings.resx`; find the repo root from `Diag.slnx` as `NoBypassTests` does).
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests`. Expected: FAIL (projects missing).
- [ ] **Step 3: Create** the two projects, the licence files and the minimal window; add both to `Diag.slnx`; write `Text` and the first keys (`App.Title`, `App.Independent` = "Independent software. Not affiliated with any car maker.").
- [ ] **Step 4: Run** `dotnet build Diag.slnx && dotnet test Diag.slnx`. Expected: green, including the new app tests.
- [ ] **Step 5: Run the app once** (`dotnet run --project src/Diag.App`) and confirm a window opens. Expected: a window titled DriveCheck. Close it.
- [ ] **Step 6: Checkpoint.**

---

### Task 6: Theme from the mockup tokens

**Files:**
- Create: `src/Diag.App/Theme/Tokens.Light.axaml`, `Tokens.Dark.axaml`, `Styles.axaml`, `ThemeChoice.cs`, `ThemeService.cs`
- Modify: `src/Diag.App/App.axaml`
- Test: `tests/Diag.App.Tests/Theme/ThemeTests.cs`

**Interfaces:**
- Consumes: `docs/design/tokens.json` (Task 2).
- Produces:
  - `public enum ThemeChoice { System, Light, Dark }`.
  - `public sealed class ThemeService { public void Apply(ThemeChoice choice) }` sets `Application.RequestedThemeVariant` (`Default` for System).
  - Brush resources `Brush.Bg, Brush.Surface, Brush.Border, Brush.Text, Brush.Muted, Brush.Accent, Brush.AccentSoft, Brush.OnAccent, Brush.Ok, Brush.OkSoft, Brush.Warn, Brush.WarnSoft, Brush.Stop, Brush.StopSoft`, defined per theme variant with the values from `tokens.json`; style classes `card` and `pill` (with `ok`, `warn`, `stop`, `info`).

- [ ] **Step 1: Write the failing tests:** `Tokens_EveryColourIsDefinedInLightAndDark` (all 14 names resolve in both variants); `Tokens_MatchTheExportedValues` (read `docs/design/tokens.json`; each brush colour equals the exported hex for that theme); `Contrast_TextOnBg_AtLeast4Point5_InBothThemes` and `Contrast_OnAccentOnAccent_AtLeast4Point5_InBothThemes` (WCAG relative-luminance formula); `Apply_Dark_SetsTheDarkVariant`, `Apply_Light_SetsTheLightVariant`, `Apply_System_UsesTheDefaultVariant`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter ThemeTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the token dictionaries and styles from `tokens.json`. If a contrast test fails because of the mockup's own values, record it in the ledger as a ruling and keep the mockup's values (the owner approved them); do not silently change colours.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 7: App settings

**Files:**
- Create: `src/Diag.App/Features/Settings/AppSettings.cs`, `AppSettingsStore.cs`
- Test: `tests/Diag.App.Tests/Features/Settings/AppSettingsTests.cs`

**Interfaces:**
- Consumes: `ThemeChoice` (Task 6), `SafetyLimits` (`Diag.Services.Safety`).
- Produces:
  - `public enum DistanceUnit { Kilometres, Miles }`
  - `public sealed record AppSettings(ThemeChoice Theme, DistanceUnit Units, bool ExpertMode, bool KeepSessionLog, bool HideVin, double MinVoltsClearFaults, double MinVoltsCbsReset)` with `static AppSettings Defaults` (System, Kilometres, false, true, true, 12.0, 12.2) and `SafetyLimits ToSafetyLimits()`.
  - `public static class AppSettingsStore { public static AppSettings Load(string dataDir); public static void Save(AppSettings settings, string dataDir) }` using `<dataDir>/app-settings.json` (separate from the CLI's `settings.json`). Each field is validated on load: an unknown theme or unit, a non-number, or a voltage outside **11.0 to 14.5** becomes that field's default; the rest of the file is kept.

- [ ] **Step 1: Write the failing tests:** `Load_MissingFile_ReturnsDefaults`; `SaveThenLoad_RoundTrips`; `Load_NotJson_ReturnsDefaults`; `Load_VoltageOutsideRange_ReplacesOnlyThatField` (11.0 and 14.5 are kept; 10.9, 14.6, NaN, -1 become the default for that field); `Load_UnknownThemeName_BecomesSystem`; `Load_ExtraUnknownFields_AreIgnored`; `ToSafetyLimits_UsesTheTwoVoltages`; `Save_CreatesTheFolder`.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter AppSettingsTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 8: The session (real car and demo car)

**Files:**
- Create: `src/Diag.App/Session/AppSession.cs`, `SessionOpener.cs`
- Modify: `src/Diag.App/ServiceRegistration.cs`
- Test: `tests/Diag.App.Tests/Session/SessionOpenerTests.cs`

**Interfaces:**
- Consumes: Task 1 types (`CarConnector`, `CarTarget`, `IKnowledgePackSource`, `ICarStoreOpener`, `DataFolders`, `VinFormat`, `SimulatedCar`, `SimulatedVehicleState`, `UnavailableReadings`), Task 4 (`LastCheck`), `VehicleAnnouncement` (`Diag.Protocols.Hsfz`).
- Produces:
  - `public sealed class AppSession : IAsyncDisposable` with `UdsClient Client`, `byte GatewayUnit`, `string Vin` (full; never put on screen), `string MaskedVin` (via `VinFormat.Mask`), `string GatewayText` (the gateway's IP address, or `"demo"`), `bool IsDemo`, `CarStore Store`, `KnowledgePack Pack`, `IBatteryVoltageSource Voltage`, `IIgnitionStateSource Ignition`, `ICbsSource Cbs`, `string DataFolder`.
  - `public interface ISessionOpener { Task<AppSession> OpenRealAsync(VehicleAnnouncement car, CancellationToken ct); Task<AppSession> OpenDemoAsync(CancellationToken ct); }` and `SessionOpener(string dataDir, IDiagSessionFactory sessions, IKnowledgePackSource packs, ICarStoreOpener stores, TimeProvider time)`.
  - Real: connects to the announced address on the default ENET port with tester `0xF4`, reads the VIN from the gateway, opens the car file in `dataDir`, loads the **real** pack (`packs.DefaultDirectory(simulated: false)`), readings are `UnavailableReadings`. Demo: starts the simulator (`SimulatedCar.StartAsync`), uses the **demo** pack, the car file in `DataFolders.Demo(dataDir)`, `SimulatedVehicleState(12.6, engineRunning: false)`, `UdsClient.P2` 300 ms, and, if the demo file has no last check, saves one: 12 days before `time.GetUtcNow()`, 4 units, 2 faults, `Verdict.CheckSoon`. `DisposeAsync` closes the connection, stops the simulator (demo) and closes the car file.

- [ ] **Step 1: Write the failing tests** (the "real" test starts a `VirtualGateway` on loopback and announces its address; temp data folder): `OpenDemo_UsesTheDemoFolderDemoPackAndDemoReadings` (folder is `DataFolders.Demo(dir)`, `Pack.IsDemo`, `IsDemo`, `Voltage` reads 12.6, nothing written under `dir/cars`); `OpenDemo_SeedsALastCheckOnce` (second open keeps the same record); `OpenReal_UsesTheRealPackAndUnavailableReadings` (`!Pack.IsDemo`, `!IsDemo`, voltage is `null`, car file is under `dir/cars`, never under `dir/demo`); `OpenReal_ReadsTheVinFromTheCar_AndMasksIt` (`MaskedVin` is `WBA…0001`; the full VIN does not appear in `MaskedVin` or `GatewayText`); `OpenReal_GatewayThatCannotBeReached_ThrowsACommunicationError` (`CommunicationErrors.IsCommunicationError` is true); `Dispose_ReleasesTheCarFile_AndStopsTheSimulator` (the car file can be deleted afterwards; a second dispose is harmless).
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter SessionOpenerTests`. Expected: FAIL.
- [ ] **Step 3: Implement** and register `ISessionOpener` in `AddDiagApp`.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 9: The Connect screen

**Files:**
- Create: `src/Diag.App/Features/Connect/ICarFinder.cs` (with `CarFinder`), `IAdapterDetector.cs` (with `AdapterDetector`), `ConnectViewModel.cs`, `ConnectView.axaml`, `ConnectView.axaml.cs`
- Modify: `src/Diag.App/ServiceRegistration.cs`, `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Features/Connect/ConnectViewModelTests.cs`, `ConnectViewTests.cs`

**Interfaces:**
- Consumes: `ISessionOpener`, `AppSession` (Task 8), `EnetDiscovery.DiscoverAsync(TimeSpan, CancellationToken)`, `VehicleAnnouncement`, `VinFormat`.
- Produces:
  - `public interface ICarFinder { Task<IReadOnlyList<VehicleAnnouncement>> FindAsync(TimeSpan timeout, CancellationToken ct); }` (`CarFinder` wraps `EnetDiscovery`; a socket error counts as "none found").
  - `public interface IAdapterDetector { string? DetectAdapterName(); }` (`AdapterDetector`: the name of an up Ethernet network interface that is not Wi-Fi or loopback, or null).
  - `public sealed partial class ConnectViewModel : ObservableObject` with `ConnectState State` (`Ready, Searching, Found, NoCar, Connecting, Failed`), `string? AdapterText` (`Cable detected · Ethernet adapter "{name}"` or the plug-in prompt), `string? FoundCarText` (`VIN WBA…0001 · gateway 169.254.12.7`), `IReadOnlyList<string> Hints` (three, shown in `NoCar` and `Failed`: ignition on; cable in the OBD port; allow local network access when macOS asks), `string? ErrorText`, commands `SearchCommand`, `ConnectCommand`, `UseDemoCommand`, `CancelCommand`, and `event EventHandler<AppSession>? SessionOpened`.
  - Texts are the CLI's: no car found is `No car found: is the ignition on? Is the cable in the OBD port under the dashboard?`; the intro "Connecting only reads information. Nothing in the car changes."

- [ ] **Step 1: Write the failing tests** (fakes for finder, detector and opener): `Search_OneCarFound_ShowsTheMaskedFoundCard` (`State == Found`, `FoundCarText` is `VIN WBA…0001 · gateway 169.254.12.7`, the full VIN appears nowhere in any exposed text); `Search_NoCarFound_ShowsNoCarWithThreeHints` (**Review Focus 2**); `Search_FinderThrowsASocketError_BehavesLikeNoCar_NoCrash`; `Search_Cancelled_ReturnsToReady`; `Search_CanBeRepeatedAfterNoCar`; `Search_WhileSearching_IsIgnored` (the command is disabled, the finder is called once); `Adapter_Detected_ShowsTheCableText`; `Adapter_NotDetected_ShowsThePlugInPrompt`; `Connect_Success_RaisesSessionOpened_WithTheSession`; `Connect_CommunicationError_ShowsFailedWithTheMessageAndHints_NoSession`; `Connect_Failure_FullVinNeverInErrorText`; `UseDemo_OpensTheDemoSession_AndRaisesSessionOpened`; `Connect_DoubleClick_OpensOnlyOneSession`. `ConnectViewTests` (headless, light and dark): the Ready state shows the title "Connect your car" and the three step labels; the NoCar state shows the hints; the "Try the demo car" link is present.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter Connect`. Expected: FAIL.
- [ ] **Step 3: Implement** the view model, the two real helpers, the view (stepper, found card, hint cards, demo link, from the exported mockup) and the text keys; register everything.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 10: The Overview screen

**Files:**
- Create: `src/Diag.App/Features/Overview/OverviewViewModel.cs`, `OverviewView.axaml`, `OverviewView.axaml.cs`
- Modify: `src/Diag.App/ServiceRegistration.cs`, `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Features/Overview/OverviewViewModelTests.cs`, `OverviewViewTests.cs`

**Interfaces:**
- Consumes: `AppSession` (Task 8), `LastCheck` (Task 4), `AppSettings.Units` (Task 7), `TimeProvider`.
- Produces: `public sealed partial class OverviewViewModel : ObservableObject` created by a `Func<AppSession, OverviewViewModel>` factory, with `Task LoadAsync(CancellationToken ct)`; texts: `HeaderText` (`VIN WBA…0001 · gateway 169.254.12.7`, or `Demo car` in demo), `LastCheckText` (`Last check: 12 days ago · 2 problems found`, `Last check: today · …`, `Last check: yesterday · …`, or `No check yet`), `ProblemsCardText`, `NextServiceText`, `BatteryText`, `IsDemo`; quick actions `RunHealthCheck`, `ClearFaultCodes`, `ResetServiceReminder`, `RegisterBattery`, each exposing `IsEnabled` (all `false` in this plan, with the key `Nav.NotYet`; `RegisterBattery` stays disabled with `Overview.ComingLater`).
- Rules: **real session:** `NextServiceText` and `BatteryText` are `Not available for this car yet.` (no number is ever shown); **demo:** battery from `session.Voltage` (`12.6 V · demo value`), next service from the first `session.Cbs` item (`Test item A: 1500 km, 60 days left · demo value`), in miles if `Units` is `Miles` (1 mile = 1.609344 km, rounded).

- [ ] **Step 1: Write the failing tests** (fixed `TimeProvider`, temp data folder): `Load_NoLastCheck_ShowsNoCheckYet`; `Load_LastCheck12DaysAgo_ShowsRelativeTimeAndCount` (`Last check: 12 days ago · 2 problems found`); `Load_LastCheckToday_Yesterday_OneProblem` (wording: `today`, `yesterday`, `1 problem found`); `RealSession_BatteryAndNextService_AreNotAvailable_NoNumbers` (**Review Focus 5**: no digit or unit appears in either text); `DemoSession_ShowsLabelledDemoValues`; `DemoSession_Miles_ConvertsDistances`; `Header_ShowsTheMaskedVinOnly` (**Review Focus 3**); `QuickActions_AreAllDisabled_InThisPlan`; `RegisterBattery_SaysComingLater`; `Load_StoreFailure_ShowsNotAvailable_NoCrash`. `OverviewViewTests` (headless, light and dark): the hero text "Check your car's health" and the three cards are shown; in demo the card values carry the "demo value" label.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter Overview`. Expected: FAIL.
- [ ] **Step 3: Implement** the view model and the view (hero, quick actions, three cards, from the exported mockup) and the text keys; register the factory.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 11: The shell: navigation, DEMO banner, close guard

**Files:**
- Create: `src/Diag.App/Shell/ShellViewModel.cs`, `NavigationItem.cs`, `CloseGuard.cs`, `IDialogService.cs`, `IOperationTracker.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs` (replace the Task 5 placeholder)
- Test: `tests/Diag.App.Tests/Shell/ShellViewModelTests.cs`, `CloseGuardTests.cs`, `MainWindowTests.cs`

**Interfaces:**
- Consumes: `AppSession` (Task 8), `ConnectViewModel` and its `SessionOpened` event (Task 9), `OverviewViewModel` and its factory `Func<AppSession, OverviewViewModel>` (Task 10). Tests build the shell with fake finder, detector and opener under a real `ConnectViewModel`.
- Produces:
  - `public sealed record NavigationItem(string Key, string TitleKey, bool IsEnabled)`; the sidebar order is `overview`, `health-check`, `problems`, `service`, `settings` (as the mockup). In this plan only `overview` is enabled; the others are disabled with the tooltip text key `Nav.NotYet`.
  - `public sealed partial class ShellViewModel : ObservableObject` created as `ShellViewModel(ConnectViewModel connect, Func<AppSession, OverviewViewModel> overviewFactory)`; it subscribes to `connect.SessionOpened`. Members: `ObservableObject Current`, `AppSession? Session`, `IReadOnlyList<NavigationItem> Items`, `NavigationItem? SelectedItem`, `bool ShowSidebar`, `bool IsDemo`, `void OnSessionOpened(AppSession session)`, `Task DisconnectAsync()` (disposes the session, returns to Connect).
  - `public interface IDialogService { Task<bool> ConfirmAsync(string message, CancellationToken ct = default); }` (the window implements it with a modal) and `public interface IOperationTracker { bool IsBusy { get; } IDisposable Begin(string description); }` with a default implementation counting active operations.
  - `public sealed class CloseGuard(IOperationTracker tracker, IDialogService dialogs) { public Task<bool> CanCloseAsync(); }`: true at once when nothing is running; otherwise asks `dialogs.ConfirmAsync(Text.Get("Close.Busy"))` and returns the answer. `MainWindow`'s closing event is held while it asks.

- [ ] **Step 1: Write the failing tests:** `Shell_StartsOnConnect_WithoutSidebar`; `Shell_AfterSessionOpened_ShowsOverviewAndSidebar`; `Shell_DemoSession_ShowsTheDemoBanner_RealSessionDoesNot`; `Shell_OnlyOverviewIsEnabled_InThisPlan` (the other four items are disabled and can't be selected); `Shell_Disconnect_DisposesTheSessionAndReturnsToConnect`; `Shell_Disconnect_TwiceIsHarmless`; **Review Focus 1:** `CloseGuard_NothingRunning_ClosesWithoutAsking`, `CloseGuard_OperationRunning_AsksAndFollowsTheAnswer` (yes → true, no → false, the dialog text is `Close.Busy`), `CloseGuard_AfterTheOperationEnds_DoesNotAsk` (dispose the token from `Begin`); `MainWindowTests` (headless, light and dark): the window shows the independence notice text and, in demo, the DEMO banner.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter "Shell"`. Expected: FAIL.
- [ ] **Step 3: Implement** the shell and register it. Sidebar and banner use the Task 6 styles and `Text` keys.
- [ ] **Step 4: Run** `dotnet test Diag.slnx`. Expected: green.
- [ ] **Step 5: Checkpoint.**

---

### Task 12: Wire it together and finish the slice

**Files:**
- Modify: `src/Diag.App/Program.cs`, `src/Diag.App/App.axaml.cs`, `src/Diag.App/ServiceRegistration.cs`
- Test: `tests/Diag.App.Tests/EndToEndTests.cs`
- Create: `docs/notes/app-run-notes.md`

**Interfaces:**
- Consumes: everything above.
- Produces: the app starts on Connect, loads `app-settings.json` from `DataFolders.Default()` (or the folder in the `DIAG_DATA_DIR` environment variable, for tests and demos), applies the theme, and runs the shell.

- [ ] **Step 1: Write the failing end-to-end tests** (headless, temp data folder, fake finder and detector, real `SessionOpener` on the simulator): `EndToEnd_UseDemo_ShowsOverviewWithDemoBannerAndMaskedVin`; `EndToEnd_Disconnect_ReturnsToConnect_AndCarFileIsReleased`; `EndToEnd_DarkThemeSetting_AppliesAtStartup` (write `app-settings.json` with Dark first); `EndToEnd_CorruptSettingsFile_StartsWithDefaults` (**Review Focus 4**).
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter EndToEnd`. Expected: FAIL.
- [ ] **Step 3: Implement** the start-up wiring.
- [ ] **Step 4: Write `docs/notes/app-run-notes.md`:** how to run (`dotnet run --project src/Diag.App`), that the macOS local-network permission belongs to the terminal under `dotnet run`, that nothing in this slice changes the car, what is disabled until plans 04-2 to 04-4, and the first-real-car checklist for the app (discover, connect, Overview shows "not available" for battery and service).
- [ ] **Step 5: Run** `dotnet build Diag.slnx && dotnet test Diag.slnx`, then **run the app** and click through: Connect → "Try the demo car" → Overview with the DEMO banner → Disconnect. Expected: all tests green; the click-through works in light and dark (switch your Mac's appearance).
- [ ] **Step 6: Checkpoint.** List all changed and created files and update the ledger.

**End of plan:** one fresh reviewer (opus, no git; give it the file list and the Review Focus), as for plans 01–03.
