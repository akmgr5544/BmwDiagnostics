# Desktop app (macOS first): design

- **Status:** draft for owner approval
- **Date:** 2026-12-08
- **Builds on:** `docs/superpowers/specs/2026-11-21-bmw-diagnostics-mvp-design.md` (the product intent, §2 goals and anti-goals, §3 constraints, §5 layers, §6a decisions) and `docs/superpowers/specs/2026-12-07-guarded-writes-and-clean-clear-design.md` (the safety gate). Where this document is silent, those rule.
- **Mockups (approved 2026-11-21):** `docs/design/drivecheck.fig`, 8 screens in light and dark. Working name **DriveCheck** (a neutral name; final naming comes later).

## 1. Intent: what and why

Plans 01–03 built the engine: connect over ENET, read fault codes, explain them, clear them safely, guide a service-reminder reset, keep an audit log. All of it is reachable only from a command line. Plan 04 puts the approved screens on top of it, so a DIY BMW owner who is not a mechanic can use it with no training.

**Primary user:** a DIY owner. **Secondary:** an independent shop or hobbyist, served by **Expert mode** (raw data, editable limits).

**First platform: macOS** (Apple Silicon and Intel), run on the simulator now and on the owner's F36 and G30 when the owner is with them. **Windows tests start only after the app is fully finished on the Mac** (owner's decision, 2026-12-08). The code stays cross-platform, but Windows is neither tested nor packaged in this work.

**What success looks like:** on the Mac, against the simulator ("demo car"), a person can do the whole journey without help: connect, run a health check, understand each problem, clear the codes through the safety check and see an honest result, do a guided service-reminder reset, and change settings. Every number on screen is either real, or clearly marked "not available yet" or "demo".

## 2. Goals, non-goals, anti-goals

### Goals
1. The 8 approved screens, working end to end: **Connect, Overview, Health check report, Problem detail, Before we clear (safety check), After clear (result), Service, Settings**, in light and dark.
2. Every change to the car goes through the existing gate (`GuardedActionRunner`). The app never writes any other way.
3. A **demo car** mode (the simulator) so the whole app can be worked on, tested and shown without a car, always visibly labelled DEMO.
4. Plain language everywhere, errors that say what to do, and the same honesty rules as the CLI: unknown means unknown; no all-clear when something wasn't checked.
5. **Save report** and **Copy for mechanic** (plain text), and a **trace export** (traffic log with the VIN hidden) for support.
6. All user-facing text lives in language-keyed resources, English only for now (MVP spec §6a).

### Non-goals (this work)
- Windows (testing, packaging, firewall prompt handling) and Linux. Phone, Bluetooth.
- Code signing, notarization, auto-update, installers. (A plain unsigned macOS `.app` build is optional, in the last plan.)
- Coding / hidden settings, battery registration (shown as "Coming later"), live-data dashboard, flashing, E-series, DoIP with TLS.
- Reading data the engine can't read yet on a real car (see §5.1). No identifiers are invented.
- PDF export, customer history, shop features.

### Anti-goals (a failure even if it technically works)
- A number that looks real but isn't (battery "Measured just now" on a real car that can't read it; a service due date nobody read).
- Any button that changes the car without the safety check, or that stays on when a check fails.
- "No problems found" when a unit didn't answer or not every address was checked (same rule as `diag scan`).
- A window that can be closed in the middle of a clear without the owner being told, or a clear that is left half-recorded.
- Feeling like ISTA: jargon, unexplained hex, dead-end errors.

## 3. Constraints

- All constraints of the MVP spec §3 apply: clean-room, no BMW data or code, no bypassing BMW security. No BMW logos, roundel or the words "BMW" or "ISTA" in the product's branding (the mockup footer says "Independent software. Not affiliated with any car maker."; the design references under `docs/design/reference/reference-*` are inspiration only).
- **.NET 10, Avalonia 12.2.1** (the newest stable; owner's choice on 2026-12-08, replacing "Avalonia 11"), MVVM with **CommunityToolkit.Mvvm**, **Microsoft.Extensions.DependencyInjection** (already used by the CLI). New third-party packages need a `third_party_licenses/` entry.
- **Layering (MVP spec §5):** the app depends on `Diag.Services`, `Diag.Knowledge`, `Diag.Protocols`, `Diag.Transports` and, for the demo car, `Diag.Simulator`; nothing depends on the app, and the app does **not** reference `Diag.Cli`. The app talks to the car **in-process** through those libraries, no separate engine. Code the app and the CLI both need moves out of the CLI first (§5.9).
- **No git commands by the AI** unless the owner asks (`CLAUDE.md`).
- **Folder style:** concern folders inside libraries, **feature folders in the app**, tests mirror the source folders, no catch-all folders (owner's preference, see §5.2).
- Tests need no car: view-model tests run against the simulator over loopback, as the existing tests do.
- macOS notes: the macOS local-network permission prompt appears the first time the app looks for the car; the Connect screen must explain it (mockup card "Allow local network access"). When the app runs from `dotnet run` the permission belongs to the terminal that started it. That is acceptable for now. If real-car discovery from `dotnet run` turns out not to work reliably on the owner's Mac, the unsigned `.app` build (plan 4) is pulled forward. The demo car uses loopback and needs no permission.

## 4. Approaches considered

**Build order**

| Approach | Trade-offs | Decision |
|---|---|---|
| **Slice by slice:** shell and colours first, then each screen end to end on the simulator in the order a user meets them | Every slice works and is tested before the next; the owner can use it early. Some shared pieces are refined as screens arrive. | **Chosen (owner, 2026-12-08)** |
| Logic first, screens after | Safest logic, but nothing visible until late. | Rejected |
| Look first (all screens on fake data, wire later) | Fast to see, but rework when real data doesn't fit. | Rejected |

**Project layout**

| Approach | Trade-offs | Decision |
|---|---|---|
| **One project `Diag.App`, feature folders** | Same style as the CLI; everything of one screen sits together; tests mirror it. | **Chosen (owner, 2026-12-08)** |
| Two projects (screens + logic) | Easier to test in isolation; more projects to maintain. | Rejected |
| Views/ViewModels/Models folders | Familiar, but one screen is spread over several folders. | Rejected |

## 5. The design

### 5.1 Screens, and where each number comes from

Each screen below lists its content (from the approved mockups) and its data source. **Rule: where the engine can't read something on a real car, the screen says "not available for this car yet" (or hides the card). The demo car shows made-up values, always under the DEMO banner.**

1. **Connect.** Three steps with a stepper: plug in the cable (shows the detected Ethernet adapter name), switch the ignition on, find your car (discovery, then the "found car" card with VIN masked as `WBA…0001` and the gateway address). Blocked states from the mockup: **No car found** (with a Try again button and the plain-language hints), **Allow local network access** (the macOS permission card), and **Read only** ("Connecting only reads information. Nothing in the car changes."). Source: `CarConnector`/discovery and `ReadVinAsync`. Extra (my call): a small "No car handy? Try the demo car" link.
2. **Overview.** Header (connection state, VIN masked, gateway address), the "Check your car's health" hero with **Run health check**, quick actions (**Clear fault codes**, **Reset service reminder**, **Register a new battery** shown as "Coming later"), and three cards: **Problems** (counts from the last check), **Next service**, **Battery**. Sources: last health check; "Last check: …" comes from a small record stored on this computer (§5.5) or "No check yet". The mockup's car year, model and kilometres, **Next service** and **Battery** are not readable on a real car yet: those show "not available for this car yet". Demo car shows made-up values.
3. **Health check report.** Heading and time, four stat tiles (OK, Problems, Stop, No reply), then rows grouped by severity with pills (Stop, Soon, Info, No reply), a verdict sentence, **Re-check**, **Export** (saves a report), and **Clear** for the codes that can be cleared. Source: `HealthReport` and its `Verdict`, worded exactly as `diag scan` words it today (single source of wording, see §8). Units that didn't answer are shown as "No reply" with "Often normal if the option isn't fitted to your car" only for optional units. (The optional flag already exists: `optional: true` in the pack's `modules.yaml`, `KnownModule.Optional`, `ModuleResult.Optional`. No schema change.)
4. **Problem detail.** The fault's title, unit and code, **How serious is it?** (pill and sentence), **What it means**, **Common causes**, **What you can do** (from the knowledge pack; fields the pack doesn't have are simply not shown, never guessed), and a collapsed **Details for a mechanic** (control unit name and address, status, raw status byte, in Expert mode the raw bytes) with **Copy for mechanic**. The mockup's **Times seen / First seen at / Last seen at** need extended data the engine doesn't read yet: shown as "not available yet". A code not in the pack shows "Not yet described" with severity unknown.
5. **Before we clear the codes.** The three checks from the mockup (battery voltage, ignition, charger), the **What will happen** summary (the gate's summary, including the emissions-readiness note), and **Clear N codes now / Cancel**. The Clear button stays off until every check passes or has been confirmed. On a real car voltage and ignition can't be read, so each of those two rows becomes a question the owner answers ("Can't read the battery voltage. Is a battery charger connected?"), exactly as the CLI asks. This screen **is** the gate's prompt (§5.3). The footer says to keep the ignition on and not unplug the cable until it's finished.
6. **After clear (result).** The three groups from the clear report: **Cleared**, **Came back** (with "See what it means →"), **Didn't reply**; units not confirmed cleared list their earlier codes; **Back to report**; **Save before/after report**. Also the plain notes for failure after a change ("This stopped after the car was changed… see your saved fault list"). Source: `ClearReport` and `RunResult`.
7. **Service.** The service-reminder list (oil, brake fluid, brake pads, vehicle check) with due-soon pills, "Read from your car's own service reminder just now". Real car today: "not available for this car yet" and only the guided reset is offered. **Reset after a service** → **Start guided reset**: the stepper shows the generic steps one at a time (the gate's step prompt), reads the values before and after when readable, and ends with the same four outcomes as `diag cbs-reset`, in the same words. **Register a new battery**: "Coming later".
8. **Settings.** Appearance (Light / Dark / Same as computer), distance units (kilometres / miles), **Expert mode**, **Limits** (minimum battery voltage for clearing codes, for the service reminder reset; shown only in Expert mode; battery registration row disabled), **Logs and troubleshooting** (keep a log of each session, hide VIN in saved files, **Export trace for support**), and **About** (app version, fault-code library version, supported cars "G30, F36 (tested)", the independence notice). A **saved fault lists** section lists, previews counts for and deletes the lists saved before clears, and sets automatic deletion, mirroring `diag snapshots` (owner's earlier decision that saved lists are deletable).

### 5.2 Structure

```
src/Diag.App/
  Program.cs  App.axaml  ServiceRegistration.cs
  Shell/            main window, sidebar, navigation, DEMO banner, busy overlay
  Theme/            colour tokens (light + dark) taken from the mockups, styles
  Shared/           Card, Pill, Stat tile, Stepper, dialogs, converters
  Features/
    Connect/  Overview/  HealthCheck/  Problems/  ClearCodes/  Service/  Settings/
        each: <Name>View.axaml, <Name>ViewModel.cs and what only that screen uses
tests/Diag.App.Tests/   mirrors the folders
```

- A **view model per screen**, kept free of Avalonia types so it can be tested without a window. Views only bind and lay out. No logic in code-behind except view-only glue.
- **Navigation:** the sidebar (Overview, Health check, Problems, Service, Settings, as in the mockups) plus drill-down screens (Problem detail, Before we clear, After clear, guided reset). Which sidebar items are enabled depends on the connection state (nothing but Connect and Settings before a car is connected).
- **Session:** one object holds the current connection (client, VIN, car store, knowledge pack, demo flag), created by Connect and disposed on disconnect or exit.
- **Long jobs** (scan, clear, reset) run off the UI thread with progress (`HealthCheckProgress`) and a **Cancel** that uses the same cancellation as the CLI's Ctrl+C. **Closing the window during a clear asks first** (the window's closing event is held while a modal question is shown): "A clear is in progress. Closing now stops before the next control unit. The unit being cleared right now may still finish. Stop anyway?" On yes the run is cancelled the same way as Ctrl+C in the CLI: it stops before the next unit, a clear already sent can't be taken back, the audit log records the interruption and the units a clear was sent to (plan 03), and the window then closes. The screen never claims the car was left untouched. The close logic lives in the view model and is tested there; the dialog itself needs no test.
- **UI text** lives in language-keyed resources (English now); no literal user text in views or view models. Severity, verdict and outcome wording is shared with the CLI where possible (§8).
- Time and the demo/real switch are injected, so tests control them.

### 5.3 Using the safety gate from screens

- The app implements `IActionPrompt`: the Before-we-clear screen shows the summary and the owner questions; the guided-reset screen shows steps. Closing or cancelling a prompt counts as "no".
- **Small change to plan 03's code (needed by screen 5):** today the gate only *asks* questions. The screen also needs to *show the check results* (battery measured, ignition state, "can't read, please confirm"). The gate will hand the guard's result to the prompt before it asks. **Contract (my call):** the gate calls a new `IActionPrompt.ShowChecksAsync(GuardResult, CancellationToken)` right after the checks, before any question. The questions stay one at a time at the gate (`ConfirmFactAsync` per fact, then `ConfirmAsync` for the summary), so plan 03's logging of each confirmation is unchanged. The screen shows all check rows at once; each "can't read" row has its own confirm control and its `ConfirmFactAsync` call completes when the owner confirms it (or answers "no" if the owner cancels); `ConfirmAsync` completes when the owner presses Clear. The CLI's prompt can print the check lines or ignore the call; its other output is unchanged. The no-bypass rule is unchanged: the app creates no `WriteContext` and calls no write method.
- A refusal (low voltage, engine running) is shown on screen 5 with the same plain message and what to do; the Clear button stays off.

### 5.4 Demo car

The simulator (`VirtualGateway`) runs in the same process on loopback, exactly as `diag --sim`. Every screen shows a DEMO banner in demo mode. Demo values (battery, service values, "last check") are made up and labelled. They come from the same shared demo code the CLI's `--sim` uses (`SimulatedVehicleState` and `SimulatedCar`, moved per §5.9), so the guided reset has readable before and after values in demo, in the app and in the CLI alike. Demo mode writes into a **separate demo data folder**, never the owner's real car data (this also fixes the plan 03 review's deferred note that `--sim` runs used the real folder, for the app).

### 5.5 Data kept on this computer

- **Per-car file** (existing `CarStore`): the audit log and saved fault lists as today, plus one new small record, **last check** (time, number of units, number of faults, verdict). Written after each health check.
- **One data folder for the CLI and the app** (the same default, `<user data>/Diag`, the same `cars/` files and the same `settings.json` for the saved-list retention). Demo mode uses `<data folder>/demo` instead. The CLI does not write "last check" and does not read the app's settings: its safety limits stay the fixed defaults.
- **App settings file** (`app-settings.json`, separate from the CLI's `settings.json`; same approach as `StoreSettings`): theme, units, Expert mode, session logging, hide VIN, voltage limits. A missing or unreadable file means the defaults. Limits are validated (a sensible range) and feed `SafetyLimits`.
- **Knowledge pack:** the app bundles the shipped packs as content next to its executable (`knowledge/**`, as the CLI does) and loads them through the shared pack source (§5.9). "Fault-code library" in About shows the loaded pack's id and version.
- "Hide VIN in saved files" masks the VIN in reports and trace exports (`WBA…0001`).

### 5.6 Reports and trace export

- **Save report / Save before/after report / Copy for mechanic:** plain text, English, VIN masked by default (full VIN only if the owner turns masking off). The health report text and the before/after text are built from the same models the screens use.
- **Trace export:** a recording wrapper around the transport writes each message (direction, time, unit, hex bytes) to a file when "keep a log" is on; the export masks the VIN bytes. Nothing is sent anywhere; the owner chooses where to save it.

### 5.7 Theme

**The mockups are only in `drivecheck.fig`** (a binary file). The first task of plan 1 exports one PNG per screen and theme and the token values (colours, spacing, type sizes) from it into `docs/design/` (via the OpenPencil MCP, which needs the owner to open the `.fig` in OpenPencil; fallback: read the values straight out of the file as plan 02 did for text). The views are built from those exports, so the tokens are extracted, not invented. Colour tokens from the mockups (`Color/bg, surface, border, text, muted, accent, accentSoft, onAccent, ok, okSoft, warn, warnSoft, stop, stopSoft`) as Avalonia resources for light and dark, plus "Same as computer". Fonts: system fonts or open ones; no BMW typefaces. Contrast must be readable in both themes (the mockups were checked).

### 5.8 Errors

Every failure has a human message and a next step, as in the CLI: no car found, car went to sleep, permission denied, a unit that doesn't answer, a failure after a change. The car file can't be opened is a message, not a crash. Unexpected exceptions show a plain "Something went wrong" with an export-trace hint and never leak fault codes into the audit log (plan 03 rule).

### 5.9 Shared code that moves out of the CLI first (my call)

The connection and demo code is `internal` to `Diag.Cli` today, so the app can't use it. Before any screen, plan 1 moves it into libraries and the CLI uses it from there (its 51 tests stay green, so the move is a refactor with a safety net):

- `Diag.Services/Connection/`: `CarConnector`, `CarConnection`, `CarTarget`, `DiagSession` and its session factory (made public).
- `Diag.Services/Demo/`: `SimulatedCar` and `SimulatedVehicleState` (the demo car and its made-up readings). `Diag.Services` therefore references `Diag.Transports` and `Diag.Simulator`.
- `Diag.Knowledge/Loading/`: the knowledge pack source (`IKnowledgePackSource`, `KnowledgePackSource`).
- Staying in the CLI: everything that prints, parses options or is CLI-specific (`ConnectionOptions`, `SimulationOptions`, `PackLoading`, the commands).

## 6. Test strategy

- **View-model tests** for every screen against the simulator (connect, scan, clear with each misbehaving unit the simulator can produce, guided reset outcomes, settings validation, last-check record, demo-folder separation). No window needed.
- **Headless smoke tests** (Avalonia headless) render each screen in light and dark and check key text, plus the DEMO banner and the "not available yet" states.
- Tests for the **gate prompt** change (the screen receives check results; the CLI output is unchanged), report text, trace masking, and "closing mid-clear cancels cleanly and logs".
- A **no-bypass test** for the app: the app code never references the write method or creates a write context.
- **Baseline:** the app's tests use **xUnit v3** with `Avalonia.Headless.XUnit` (that package needs v3; the other test projects stay on xUnit 2.9.3); `TreatWarningsAsErrors` stays on. If an Avalonia analyzer warning can't be fixed, suppress that one warning in the app project with a comment saying why. **Plan 1's acceptance is on the demo car**; discovering a real car from the Mac is not an acceptance test (the cars are away) and is covered by the manual checklist in plan 4.
- No test needs a car or Windows.

## 7. How the work is split (four plans, one at a time)

1. **Move the shared code out of the CLI (§5.9)**, export the mockups and tokens, then **shell, theme, Connect, Overview**, demo car, session, app settings skeleton, the gate-prompt change.
2. **Health check report and Problem detail**, last-check record, Save report, Copy for mechanic.
3. **Clear flow (Before we clear, After clear) and Service** (list, guided reset).
4. **Settings (all of it), saved fault lists, trace export, polish**, optional unsigned macOS `.app` build, a manual checklist for the first real-car session with the app.

## 8. Left to the builder

- Exact view-model and file names within §5.2; the navigation mechanism; resource format for the text keys.
- The exact shape of the gate's "show check results" hook (§5.3); how the shared wording (verdicts, outcomes) is moved so the CLI and the app share one copy.
- The detection of the Ethernet adapter name for the Connect screen, and how the busy/cancel UI looks, within the mockups.
- Voltage-limit ranges, the trace file format, and report text layout, within §5.5–5.6.
- Which Avalonia packages (icons, headless testing) are used, with licences recorded.

## Change notes

- **2026-12-08 (while writing plan 04-1):** Avalonia 12.2.1 instead of 11.x (owner's choice, because 12 is the current stable release); the app's tests use xUnit v3, which `Avalonia.Headless.XUnit` 12.2.1 requires (checked: it runs under `dotnet test` on .NET 10).

