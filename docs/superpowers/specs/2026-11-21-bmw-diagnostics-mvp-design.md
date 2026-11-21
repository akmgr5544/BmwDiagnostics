# BMW Diagnostics App: MVP Design

- **Status:** ready for owner approval (builder check done)
- **Date:** 2026-11-21
- **Background research:** `docs/research/bmw-diagnostic-tools.md`

## 1. Intent: what and why

BMW's own diagnostic tools (ISTA+, ISTA-P, INPA, E-Sys) are old, Windows-only, huge to install, and hard to use. That is especially true for owners who aren't mechanics. We are building a modern, simple diagnostics app that a BMW owner can install on **Windows or macOS**, plug a cable into, and use without training.

**Primary user:** a DIY BMW owner who is *not* a mechanic. They want to know what's wrong with their car, fix the easy things themselves, and avoid a dealer visit for a warning light.
**Secondary user:** an independent shop or advanced hobbyist, served by an **Expert mode** that shows raw data and technical details.

**What success looks like for the first version.** On the owner's own G30 or F36, the app can do all of the following without the owner needing ISTA:

1. Run a one-button **health check** of every control unit and show a clear, plain-language report.
2. Explain each problem: what it means, **how serious** it is, and what usually causes it.
3. **Clear fault codes cleanly**: clear every unit, re-scan, and report any code that comes straight back as a real, persistent fault.
4. Do **service resets**: the oil/service reminder (CBS) reset, and new-battery registration.
5. Stay **safe**: check battery voltage and ignition state before anything that changes the car, and explain each action before doing it.

## 2. Goals, non-goals, anti-goals

### Goals (MVP)
- Works on **Windows 10/11 and macOS (Apple Silicon and Intel)** from one codebase, with both platforms tested from the start.
- Supports **F-series and G-series cars over an ENET (Ethernet) cable**. The test cars are a G30 and an F36.
- Plain-language UI by default, with an Expert mode toggle.
- Health check, fault codes (read, explain, clean clear), service resets (CBS, battery registration), and a safety framework.
- Session log and a trace export for troubleshooting.
- Fully usable with **no BMW software or data installed**.

### Non-goals (MVP; planned for later phases)
- **Coding / hidden settings** (mirror folding, seatbelt chime, and so on). This is Phase 2. It needs a per-car settings catalogue, and a mistake can upset a car's computer, so it comes after the safe features are solid.
- **E-series** support: the E90 over K+DCAN is Phase 3, the E39 over K-line is Phase 4.
- Live-data dashboard beyond the values the health check needs. A full dashboard is Phase 2.
- ECU programming or flashing, and newest-generation cars that need BMW's encrypted connection and certificates (DoIP with TLS).
- Phone app, Bluetooth adapters, Linux packaging (the architecture must not rule Linux out).
- "Bring your own BMW data" (reading a user's licensed ISTA install). This is a much later, optional feature.

### Anti-goals (a failure even if it technically works)
- **Bricking or upsetting a car.** Any write without a voltage check, a confirmation and verification is a bug.
- **Shipping BMW's data or code.** That covers SGBD/PRG files, PSdZData, the ISTA databases, CAFD/NCD files and decompiled BMW code, in any form, including "converted" copies. It would make the product illegal to distribute.
- **Bypassing BMW security.** That covers security tokens, feature unlocks (FSC/SFA), signed coding and certificates.
- **Feeling like ISTA:** jargon walls, unexplained hex codes, a 100 GB install, wizards that fail with cryptic errors.
- Telling an owner a fault is harmless when we don't actually know. Unknown means "unknown", never "probably fine".

## 3. Constraints

- **Clean-room development.** All protocol code is written by us from public standards: ISO 14229 (UDS), ISO 15765-2 (ISO-TP), ISO 13400 (DoIP), ISO 14230 (KWP2000), and public descriptions of BMW's HSFZ framing.
  - Open-source projects may be **read for understanding** but not copied or linked. EdiabasLib / Deep OBD is GPL-3, and the business model is undecided, so we must keep the option of a closed-source product.
  - Permissive (MIT/BSD/Apache) libraries may be used as dependencies.
- **ISTA data the owner has.** The owner has an ISTA data set of unconfirmed origin, most likely unlicensed.
  - It must not be copied into the repo or knowledge packs.
  - It must not be used as a reference while authoring knowledge-pack content.
  - The product must not depend on it.
- **Knowledge comes from lawful sources only:**
  - public standards (generic OBD-II fault codes, described in our own words);
  - **observation of the owner's own four cars** (what each unit reports, before and after);
  - **publicly posted community knowledge** (forums, guides, open docs). This means individual facts, such as what a code means, which control unit has which address, or which identifier reads battery voltage, each **restated in our own words**, with the source noted in the pack entry's metadata. **Never copy whole lists or tables.** This is the owner's decision. **A lawyer must review the knowledge packs before any public release.**
  - later, information BMW must publish to tool makers under EU Regulation 2026/699.
- **Platforms:** .NET 10, Windows and macOS. No admin rights needed for normal use. No kernel drivers for ENET.
- **Repository rule:** no git operations by the AI unless the owner asks (see `CLAUDE.md`).

## 4. Approaches considered

| Approach | Trade-offs | Decision |
|---|---|---|
| **A. Native desktop app: .NET 10 + Avalonia** | One C# codebase for Windows and macOS. Direct access to network and serial ports for the cables. Fast start, small install, fits the owner's Rider/.NET skills. Smaller UI ecosystem than web. | **Chosen** |
| B. Web-style desktop app (Electron/Tauri) with a .NET engine | Faster to make pretty, but two runtimes in one app, a bigger download, and an extra layer between UI and cable for high-rate data. | Rejected |
| C. Phone app with a Bluetooth OBD adapter | Popular for DIY, but the owner has cables, not adapters. Phones are weak for long jobs like battery registration. Bluetooth adds a hardware dependency. | Later companion, not the start |

**Knowledge strategy** (chosen together with A): the app ships its own **knowledge packs**, versioned data files separate from the code, starting with generic OBD-II codes and growing from observation of the owner's cars.

## 5. Decided parts of the "how"

- **Stack:** .NET 10, Avalonia (MVVM with CommunityToolkit.Mvvm), SQLite (Microsoft.Data.Sqlite) for local data.
- **Car order:** G30/F36 (ENET) → E90 (K+DCAN, KWP2000 over D-CAN) → E39 (K-line, DS2).
- **Layering** (each layer depends only on the layers below it):

```
UI (Avalonia)          Health check · Fault codes · Service · Settings · Expert view
Application services   VehicleSession · HealthCheckService · DtcService ·
                       ServiceFunctionRunner · SafetyGuard · SessionLog
Knowledge layer        Knowledge-pack loader (our own YAML/JSON): module names,
                       fault-code texts + severity, service-routine definitions
Protocol core          UDS (ISO 14229) · ISO-TP · HSFZ framing   [KWP2000/DS2 later]
Transports             EnetTransport (TCP 6801 / UDP 6811 discovery)
                       SimulatorTransport (replays recorded sessions, for tests/CI)
                       [KDcanTransport (FTDI) in Phase 3]
```

- **Solution layout:**
  - `src/`: `Diag.Core`, `Diag.Protocols`, `Diag.Transports`, `Diag.Knowledge`, `Diag.Services`, `Diag.App` (Avalonia), and `Diag.Cli` (a small command-line tool for development and power users).
  - `tests/`: one test project per library, plus `Diag.Simulator`.
  - Use a neutral working name, not "BMW…", for any user-visible product name. Final naming happens at `/replica-brand`.
- **The simulator from day one.** A simulator transport replays recorded sessions from the real test cars, and a virtual gateway answers like a car. All services are tested against it, so CI never needs a vehicle. Recorded sessions from the owner's cars are stored as test fixtures. They may contain the VIN, so VINs are masked in committed fixtures.
- **Fault-code knowledge model.** Each entry has the module, the code, a plain-language title, an explanation, common causes, and a **severity**:
  - `stop` (stop driving);
  - `soon` (get it checked soon);
  - `info` (informational);
  - `unknown`.

  Codes not in the pack are shown honestly as "Not yet described" with the raw code, module name and status, and Expert mode shows the bytes. The UI never guesses severity.
- **Content work is part of the MVP.** A fault-code entry is written for every code the G30 and F36 actually report during testing, using public sources as described in §3. Free-model help (the `delegate-to-free-llm` skill) may be used for drafting, and every entry is reviewed before it's added. Severity on an entry is set only when a source supports it; otherwise it stays `unknown`.
- **Clean clear:**
  1. Read all units.
  2. Show what will be cleared and confirm.
  3. Clear each unit (UDS `0x14`).
  4. Wait a short settling time.
  5. Re-read all units.
  6. Report three groups: cleared; came back (a real or persistent fault, with explanation); and units that didn't respond.
- **Safety guard** runs before every write or routine:
  - Battery voltage must be above a threshold: if the car reports it, otherwise the owner confirms a charger is connected.
  - The car must be in the correct ignition/diagnostic state.
  - The owner sees a plain-language summary and confirms.
  - The action runs.
  - The result is verified by reading back.

  Every action is written to a per-car, append-only session log in SQLite.
- **Connection wizard.** It detects the Ethernet adapter, link-local address (169.254.x.x) and gateway discovery, and shows the VIN. Every failure gets a human message and a fix ("No car found: is the ignition on? Is the cable in the OBD port under the dashboard?"). It handles the macOS local-network permission prompt and the Windows firewall prompt.
- **Audience and distribution for the MVP: the owner plus a few friendly testers** (owner's decision).
  - Unsigned builds are fine: a macOS `.app` zip that testers right-click → Open to launch, and a Windows zip or installer.
  - No auto-update. Knowledge packs ship inside the app.
  - Code signing and notarization (Apple Developer ID, a Windows certificate), Velopack auto-update, knowledge-pack updates and the legal review all wait for a public release. The architecture must not make them hard to add.

## 6. Service functions: how they're obtained

Service resets use BMW-specific routines whose exact identifiers are not in any public standard. Each one is added to a knowledge pack only when we have a lawful, verified definition:

- **CBS (service reminder) reset.** Learn the reset by observing the car's own instrument-cluster reset menu, which owners can use on F/G cars, together with the CBS values the unit reports before and after. The app can also **guide the owner through the dashboard reset** as a fallback, so the feature is useful from day one.
- **Battery registration.** Use publicly documented community knowledge where it exists, stated as facts in our own words, and verify on the test cars before release. Until a definition is verified for a model, the app says the feature isn't available for that car yet, rather than guessing.

## 6a. Decisions settled during review (builder's calls; the owner can override)

- **SecurityAccess (UDS 0x27 seed/key) is out of scope for the MVP.** Any routine that needs it shows "This function needs security access, which isn't supported yet" instead of running. This follows from the anti-goal on bypassing BMW security. Revisit only through official tool-maker access.
- **Release gates for service functions:**
  - The CBS reset counts as done if the **guided dashboard reset** works, with the app reading the CBS values before and after to confirm.
  - A direct routine-based CBS reset is a stretch goal.
  - **Battery registration is a stretch goal, not a release gate.** When it isn't verified for a model, the app says so.
  - **Tapping the car's internal CAN buses with extra hardware is out of scope.**
- **Transport fallback.** The first spike checks whether the G30/F36 answer on HSFZ (TCP 6801) or on plain DoIP (TCP 13400, routing activation, no TLS). If either car needs plain DoIP, a DoIP transport and a DoIP simulator move into the MVP. DoIP **with TLS** stays out.
- **Safety thresholds** (conservative defaults, configurable in Expert mode):
  - **Clearing fault codes is a write.** It goes through the safety guard: voltage check and confirmation.
  - **Voltage minimums:**
    - Clearing codes needs at least 12.0 V.
    - The CBS reset needs at least 12.2 V.
    - Battery registration needs at least 12.5 V, **and** the owner confirms a charger or a healthy new battery is connected.
  - **If voltage can't be read,** the owner must confirm a charger is connected before any write.
  - **Ignition state:**
    - G30/F36: ignition on, engine off. On G-series, the app shows how to enter diagnostic mode (press start without the brake).
    - The app refuses to write if the engine is running.
- **Languages.** English only at launch, but every user-facing text (UI strings and knowledge-pack fields) is keyed by language from day one, so adding languages later needs no format change.

## 7. Phases after the MVP

1. **Phase 2:** coding and hidden settings for F/G, using a curated, human-readable catalogue built from before/after observation of the test cars. It includes backup, diff, undo and restore. Also a full live-data dashboard with charts and CSV export.
2. **Phase 3:** E90 support over K+DCAN: an FTDI transport using the Windows driver and macOS's built-in driver, with a fallback to FTDI's own library for timing; KWP2000 over D-CAN; health check, fault codes and service resets.
3. **Phase 4:** E39 support over K-line (DS2, strict timing; the 20-pin adapter for older cars).
4. **Later:** DoIP and newest cars via BMW's official tool-maker access, a phone companion, shop features (customer history, PDF reports), and optional "bring your own BMW data".

## 8. Left to the builder

- Exact project names, folder names and namespaces.
- Choice of test framework (xUnit or MSTest), mocking approach and CI provider.
- Knowledge-pack file schema details (YAML or JSON, field names), as long as packs are versioned and separate from code.
- UI layout and visual design. These come from a later `/replica-design` pass with our own brand, with mockups drawn in **OpenPencil** (installed on the owner's Mac and connected via MCP) so the owner can review and edit them. A clean, simple placeholder is fine until then.
- How the simulator records and stores sessions (pcap, JSON or a custom format).
- The order of work inside the MVP. Expected first step: a spike proving ENET discovery and one UDS request (read the VIN) on **both** Windows and macOS against the real G30/F36.
