# Plan 03 real-car checklist (clear, CBS reset, saved fault lists)

**Status: nothing in plan 03 has been run on a real car.** Every test used the simulator. This checklist is for the first time the owner is with the F36 or the G30. Record what happens in `docs/notes/` as behaviour descriptions only (VIN masked as `WBA…last4`), in the style of `fault-scan-findings.md`.

## Before you start

- A battery charger is connected, the ignition is on, the engine is off, and the ENET cable is in the OBD port.
- On a real car the app cannot read voltage or ignition state yet (no verified identifier), so it will **ask you** whether a charger is connected and whether the ignition is on with the engine off. Answer truthfully: that is the safety check.
- Data goes to your user data folder by default (on macOS usually `~/Library/Application Support/Diag`; pass `--data-dir` to choose it yourself). Add `--data-dir <folder>` to every command if you prefer a folder you can look at.
- The shipped real pack (`fg-series`) names only the gateway and has no fault entries. So **use `--probe-all`** with `clear`, or only the gateway is read and the app (correctly) finds nothing to clear.
- `clear` erases stored fault codes and may reset the engine's emissions-readiness state and its freeze-frame data. A copy of the fault list is saved first (`diag snapshots list`).

## Steps, in this order

1. **Read-only first.** `diag discover`, `diag vin`, then `diag scan --probe-all` (about 40 s). Confirm the car answers as in plan 01 and 02. On the G30 this is also the outstanding plan 01 and 02 Task 8.
2. **First clear on the F36.** `diag clear --probe-all`.
   - Expect: the charger question, the ignition question, a summary listing units as `Control unit 0xNN` with titles `Not yet described`, the readiness warning, then `Continue? [y/N]`.
   - After `y`, expect the three groups. Write down: which units accepted the clear, which refused (and the reason), which codes came back at once, and whether the 3 s settle time was enough.
   - Check `diag snapshots list`: one saved list with the right unit and code counts (the last scan found 58 faults across 23 units on the F36).
3. **Second clear.** Run `diag clear --probe-all` again. Expect either "No fault codes were found…" with no question asked, or only the faults that persist. Nothing should be written when there is nothing to clear.
4. **Deleting.** `diag snapshots delete <id>` (answer `y`), then `diag snapshots list` shows it gone. Optionally try `diag snapshots retention 30` then `off`.
5. **CBS reset, steps only.** `diag cbs-reset`. Expect the summary to say the service values can't be read for this car yet, then the generic steps, then "CBS reading is not available for this car yet…". Doing the reset on the cluster is a real change to the car (it resets a service reminder): do it only if you want that reminder reset.
6. **Repeat 1 to 5 on the G30.**

## What to record for plan 05

- Any way the cars report **battery voltage**, **ignition/engine state** and **service (CBS) values** that we could read. Each needs a lawful source (observation of your own car, or a fact from public community sources restated in our own words, with the source noted). Nothing from SGBD, ISTA or other BMW data.
- Negative response codes seen for `0x14`, any "busy" (`7F xx 21`) answers, and whether units needed longer than 3 s after a clear.
- Whether the F36's 58 faults mostly returned at once (persistent) or stayed cleared.

## Stop and look if

- The cluster shows new warnings after a clear that were not there before (note which, and which units were cleared).
- A clear stops halfway (the app says the car was changed, names the units a clear was sent to, and points to the saved fault list). The audit log in the car's file (`cars/<name>.sqlite`) lists each step; there is no command to show it yet, but any SQLite viewer can open it read-only.
- Never run with the engine running or without a charger on a weak battery.

## Known gaps carried over

- Plan 02 minors M4 (busy retry) and M5 (cap on "response pending") are now built (plan 03 Task 1) but only simulator-tested.
- No command shows the audit log yet.
