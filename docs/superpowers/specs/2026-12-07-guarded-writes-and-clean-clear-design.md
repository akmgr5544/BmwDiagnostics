# Guarded writes and clean clear: design (plan 03)

- **Status:** draft for owner approval
- **Date:** 2026-12-07
- **Builds on:** `docs/superpowers/specs/2026-11-21-bmw-diagnostics-mvp-design.md` (§5 "Clean clear", "Safety guard", §6 and §6a). Where this document is silent, that spec rules.

## 1. Intent: what and why

Until now the app only reads. Plan 03 adds the first things that **change the car**: clearing fault codes, and a guided service-reminder (CBS) reset. A wrong write can upset a car's control units, so the safety rules must be part of how a write is made, not something each feature remembers to do.

For the owner, success looks like this: one command clears every control unit's fault codes, tells the truth about what came back, and cannot run in an unsafe state. Everything is proven against the simulator, because the cars are not available during this plan.

## 2. Goals, non-goals, anti-goals

### Goals
1. **One gate for every write.** All changes to a car go through a single `GuardedActionRunner`. No feature can write without it.
2. **Clean clear** of fault codes (UDS `0x14`) with the flow from the MVP spec §5: read all units, show what will be cleared and confirm, clear each unit, wait a short settling time, re-read, report three groups (cleared, came back, did not respond).
3. **Guided CBS reset**: step-by-step instructions for the car's own dashboard reset, with the CBS values read before and after to confirm it worked.
4. **Append-only session log** in SQLite, one database per car (keyed by VIN), recording every step of every action.
5. **CLI commands** that drive all of this against the simulator.
6. **Carry-overs from plan 02** that affect writes: retry when the gateway answers busy (`7F xx 21`, item M4) and a cap on repeated "response pending" (item M5).

### Non-goals (this plan)
- **Testing on a real car.** Neither car is available. The real-car check on the F36 and the G30 is written as a separate, deferred final task and is not a release gate for this plan.
- Battery registration (a stretch goal in the MVP spec), direct routine-based CBS reset, coding, security access (`0x27`), the Avalonia screens (plan 04), and any content work (plan 05).
- Any identifier (DID or routine) for voltage, ignition state, engine state or CBS values that has not been verified from a lawful source and on a car. None is invented here.

### Anti-goals (a failure even if it technically works)
- A write path that bypasses the gate, even by accident or in a later feature.
- Telling the owner a clear succeeded when a code came straight back, or when a unit never answered.
- A guess presented as a reading: if voltage or ignition state cannot be read, the app must say so and ask the owner, never assume it is fine.
- A log that can be edited or deleted, or a failed log write that silently lets the action go ahead.

## 3. Constraints

- All constraints of the MVP spec §3 apply: clean-room, no BMW data or code, no bypassing BMW security, lawful sources only.
- **Lawful sources for identifiers.** The simulator may use made-up test identifiers that are clearly labelled as test values. Real identifiers enter a knowledge pack only through plan 05, with a source noted.
- No `git` commands by the AI (see `CLAUDE.md`).
- Layering from the MVP spec §5 stays: Services depend on Protocols and Knowledge; nothing depends on Services except the CLI and later the app.
- .NET 10, TreatWarningsAsErrors, tests next to each library (`tests/Diag.*.Tests`), simulator-based, no car needed for CI.

## 4. Approaches considered

| Approach | Trade-offs | Decision |
|---|---|---|
| A. Advisory check: `SafetyGuard.Check()` that each caller is meant to call first | Simplest. A future feature can forget the call, which is the exact failure the MVP spec names as a bug. | Rejected |
| **B. Gated runner:** all writes go through one `GuardedActionRunner` that checks, explains, confirms, acts, verifies and logs | A feature cannot skip the checks without a visible code change. Some extra plumbing. | **Chosen (owner, 2026-12-07)** |
| C. Gated runner plus a single-use permit type required by each write method | Even the runner cannot write without a permit. More ceremony than B needs at this size. | Rejected |

## 5. The design

### 5.1 The gate

A `GuardedActionRunner` (in `Diag.Services`) runs any action that changes the car, in this fixed order:

1. **Pre-checks** through a `SafetyGuard`:
   - Battery voltage at or above the action's minimum (MVP spec §6a: clear codes 12.0 V, CBS reset 12.2 V; both configurable in Expert mode).
   - Ignition on and engine off.
   - If a value cannot be read, the owner must confirm instead (a charger is connected / the engine is off). The log records that the owner confirmed it, not that it was measured.
2. **Plain-language summary** of what will happen, shown through an interface the caller supplies (CLI text now, screens later).
3. **Owner confirmation.** No confirmation, no action.
4. **The action** itself.
5. **Verification** by reading back, defined per action (for a clear: the re-read in §5.2).
6. **Log** every step above (including refusals and failures) to the session log.

The runner stops at the first failing pre-check and says why, in plain words, with what to do about it.

**No bypass.** The methods that send write requests (starting with `0x14`) are not reachable from feature code except through the runner. How that is enforced is left to the builder (§8), but the design requires **an automated test that fails if any write method can be called from outside the runner**.

### 5.2 Clean clear

Service `ClearFaultsService`, run through the gate:

1. Read the fault list of every unit (same units as the health check).
2. Summarise what will be cleared, per unit, using the knowledge pack's titles where they exist.
3. Confirm.
4. Save the fault list automatically (§5.5), then send UDS `0x14` (ClearDiagnosticInformation) to each unit that returned faults, one at a time. A unit that could not be read is never written to. The group-of-DTC value is the "all groups" value from ISO 14229.
5. Wait a settling time (configurable; default chosen by the builder).
6. Read every unit again.
7. Report three groups:
   - **Cleared:** faults that were present and are gone.
   - **Came back:** faults still present or present again after the clear. These are shown as real, persistent faults, with the pack's explanation.
   - **Did not respond:** units that did not answer the clear or the re-read. These are never counted as cleared.

**How faults are sorted (builder-check calls, owner can override).**
- A fault is identified by its unit and code. Its status bits don't change which group it belongs to, but the report shows the new status.
- **Cleared:** present before, absent after.
- **Came back:** present after, whether or not it was there before. A code that appears only after the clear is reported as new.
- **Did not respond:** a unit that was silent or failed on the clear or on either read. If it answered the first read but not the re-read, its earlier faults are listed as "not confirmed cleared". If it failed the first read but answers the re-read, its faults are shown as "found after the clear, state before unknown". They are never counted as cleared.

The summary shown before the clear says plainly that clearing can also reset the engine's emissions-readiness state and its recorded freeze-frame data, so the car may need a drive cycle before it reports "ready" again. The wording is fixed and covered by a test. (Builder-check call.)

If a unit answers the clear with a negative response (for example "conditions not correct"), that is reported for that unit and the rest continue.

### 5.3 Guided CBS reset

Service `GuidedCbsResetService`, run through the gate:

1. Read the CBS values (before).
2. Show the owner the steps for the car's own dashboard reset, one step at a time, waiting for "done".
3. Read the CBS values (after).
4. Report whether the values changed in the way a reset would change them. If the values cannot be read, the app says it could not confirm, and does not claim success.

**Open dependency.** Reading CBS values needs an identifier that has no lawful, verified source yet (MVP spec §6). So in this plan the CBS reader is an **interface with a simulator implementation using clearly-labelled test values**. The real implementation arrives with plan 05 after the owner observes it on a car. Until then, the real-car CLI command reports "CBS reading is not available for this car yet" and runs the guided steps in **steps-only mode** (no before/after confirmation).

### 5.4 Pluggable readings

Three small interfaces, each with a simulator implementation and a "cannot read" implementation:
- battery voltage,
- ignition/engine state,
- CBS values.

A "cannot read" answer is a normal, first-class result that triggers the owner-confirmation path. It is not an error.

### 5.5 Session log

- SQLite via `Microsoft.Data.Sqlite` (MVP spec §5), one file per car, named by a masked VIN form, in a per-user data folder.
- **Append-only, enforced by the database:** triggers reject UPDATE and DELETE on the log table. A test proves it.
- Each entry has: timestamp, action id, step (pre-check, summary, confirmation, action, verification, result), the target unit where relevant, and a plain-text detail. Raw request/response bytes go in Expert-level detail.
- **Saved fault lists (owner decision, 2026-12-07).** Before every clear, the app automatically saves the fault list it read in step 1 (per unit: code and status). The owner can delete these later.
  - **Kept apart from the audit log.** The audit log stays append-only. Saved fault lists live in their own table in the same file, so they can be deleted without touching the audit trail.
  - **The audit log never holds the codes.** It records only that a list was saved (when, how many units and codes) and, later, that it was deleted. So deleting a saved list leaves no trace of the codes anywhere.
  - **Deleting:** `diag snapshots list` and `diag snapshots delete` (one, or all for a car), each asking for confirmation. An optional retention period (in days, off by default) removes saved lists older than that. The owner sets it. (Builder call: off by default, because deleting data silently is the riskier default.)
  - **The clear does not run if the list cannot be saved.** Same rule as for the log.
- **If the log cannot be written, the write action does not run.** A write that cannot be recorded is refused.
- VINs are masked in anything committed to the repo (existing rule).
- **File naming (builder-check call, owner can override).** The file name is a hash of the full VIN, so two cars can never share a file. The real VIN is stored inside the database. Masking applies only to material committed to the repo. If the VIN cannot be read, the write is refused.

### 5.6 Simulator and protocol additions

- `UdsClient` gets a `0x14` request. `VirtualGateway` gets `0x14` support, with settable behaviours: clears cleanly; a unit that re-raises a given code; a unit that answers negatively; a unit that stays silent; and a battery/ignition/CBS state that tests can set.
- M4: when a unit answers `7F xx 21` (busy), retry a small, bounded number of times, then report.
- M5: cap how many "response pending" answers are accepted before giving up, so a stuck unit cannot hang a write.

### 5.7 CLI

New commands under the existing feature-folder layout (`src/Diag.Cli/Features/...`): `diag clear`, `diag cbs-reset`, and `diag snapshots list|delete` (§5.5). Both work against `--simulate` and against a real car, but on a real car they refuse to proceed until readings are available or the owner has confirmed. Output uses the existing plain-language style; error messages say what to do.

## 6. Test strategy

- Test-first, as in plans 01 and 02.
- The runner: one test per refusal (low voltage, engine running, cannot-read with no confirmation, no confirmation, log not writable), one for the full happy path, and one per ordering rule (log before and after each step).
- Clean clear: all three report groups, including a code that comes straight back, a unit that stays silent, and a unit with a negative response.
- Log: append-only (UPDATE and DELETE rejected), and that a log failure stops the action.
- The no-bypass test (§5.1).
- Saved fault lists: saved before the clear; the clear is refused if saving fails; deleting one removes it; after deleting, the audit log contains no fault codes; retention removes only lists older than the set period.
- All of it against the simulator; no test needs a car.

## 7. Deferred and open items

- **Real-car check (deferred task).** When the owner is with the F36 or G30: run `diag clear` against it, read the CBS values, and verify the owner-confirmation path. The fault list is saved automatically before the clear (§5.5), so no decision is needed first. The F36 holds 53 stored faults today.
- **Identifiers** for voltage, ignition state, engine state and CBS values: found by owner observation in plan 05, each with a source noted.
- **Plan 02 open decisions 1–4** (probe-by-default, retry of silent addresses, removing the decompiled-driver source from the research doc, the gateway module list). None blocks this plan. The module list question matters to plan 05.
- **The owner's SQLite database.** Not needed by this plan. It becomes relevant at plan 05; its origin and licence are still unknown (see the review of 2026-12-07).

## 8. Left to the builder

- Project and file names inside the existing layout, and the exact public shape of the runner and the three reading interfaces.
- How the no-bypass rule is enforced (for example `internal` write methods with a narrowly scoped friend assembly, or an architecture test that scans for callers), as long as the §5.1 test exists.
- The settling time default, the retry count for "busy", and the "response pending" cap.
- The log table's exact schema and file location, within §5.5.
- Wording of messages, within the plain-language rule of the MVP spec.

## Change notes

- **2026-12-07 (plan 03, built):**
  - **§5.2 steps 1 and 4:** the fault list is saved right after the owner confirms and before the first `0x14`, not before the confirmation, so a declined clear leaves no saved list. The clear is sent only to units that returned faults; a unit that could not be read is never written to.
  - **§5.1 and §5.5:** the audit log records only the summary title (and a line count), not the summary lines, because the lines name fault codes and the audit log never holds codes.
  - **§5.2:** when no unit has faults but a required unit could not be read, the report says nothing was cleared and also lists that unit under "did not respond", so "nothing to clear" never hides a unit we could not look at.
  - **Folders:** `Diag.Services` is split by job into `Safety/`, `Providers/`, `Actions/`, `SessionLog/`, `Snapshots/` and `Storage/` (owner's choice).
- **2026-12-07 (after the plan 03 review):**
  - **§5.1:** if anything fails after a change was sent to the car, the result is "failed after the car was changed" and names the units a clear was sent to (a unit counts as soon as the clear is about to be sent). An action that says there is nothing to change gets a context that refuses every write.
  - **§5.5:** the audit log keeps an exception's message only for known-safe kinds (car answers, timeouts, connection errors); for any other exception it keeps only the kind, because a message could contain a fault code. Each clear is recorded before it is sent.
  - **§5.2:** a unit listed with the same fault code twice counts that code once.
  - **§5.5:** the retention period is limited to 3650 days; anything larger is rejected, and a settings file with a larger value means retention is off.

