# Fault scan findings (plan 02, Task 8)

Our own traffic only, read-only (`19 02 <mask>` and `22 F190`). VIN masked. Codes and addresses are recorded as the
input for plan 05. The codes are not explained here; entries get written with sources, as spec §3 requires.

## F36, macOS, 2026-11-30 (ignition on, engine off)

### First `diag scan --host … --probe-all` (as built in Task 7): wrong

It took 13 s and found only `0x10` and `0x40`, with about 240 codes. Two assumptions were wrong:

- **Mask `0xFF` returns every code a unit supports, not its faults.** Most records had status `0x40` or `0x50`
  ("test not completed this cycle / since clear"). Unit `0x0D` sent 145 records with status `0x00`.
- **The 250 ms probe timeout dropped working units.** Units took up to 990 ms to answer.

### Raw read-only probe of the 21 units the gateway lists

The unit list comes from BmwCoder's earlier reading of this car's gateway (`22 3F 07`):
`10 5E 12 19 40 3F 06 18 1C 56 67 01 29 78 0D 35 6D 72 63 61 60`.
"Real faults" = records with testFailed, pending or confirmed set (`status & 0x0D`).

| Unit | `19 02 FF` answer | records | `19 02 0D` answer | real faults | code/status |
|---|---|---|---|---|---|
| `0x10` | 7 ms | 39 | 8 ms | 6 | `CD0420/0C`, `CD0487/0C`, `CD042F/0C`, `CD0431/0C`, `801C15/4C`, `801C20/0F` |
| `0x5e` | 61 ms | 21 | 12 ms | 0 | – |
| `0x12` | 496 ms (pending first) | 313 | 154 ms (pending first) | 2 | `213901/24`, `190302/ED` |
| `0x19` | 75 ms | 62 | timeout | 0 | – |
| `0x40` | 506 ms (pending first) | 206 | 405 ms (pending first) | 12 | `030020/0C`, `0300A0/0C`, `030410/0C`, `030490/0D`, `804080/0C`, `8040B7/0D`, `8040B9/0C`, `8040BB/0D`, `8040BD/0C`, `D90D17/0C`, `D90D26/0C`, `D90D2C/0C` |
| `0x3f` | 46 ms | 12 | 6 ms | 0 | – |
| `0x06` | timeout | – | timeout | 0 | – |
| `0x18` | 438 ms (pending first) | 60 | 341 ms (pending first) | 0 | – |
| `0x1c` | 235 ms | 112 | 64 ms | 17 | `480143/2C`, `480134/2C`, `D00420/2C`, `D01646/2C`, `D01C0C/2C`, `D01B26/2C`, `D019BF/2C`, `D016A5/2C`, `D015C4/2C`, `D018E1/2C`, `D02D54/2C`, `D01557/2C`, `D01558/2C`, `D0156D/2C`, `D01570/2C`, `D01B3F/2C`, `D01A08/2C` |
| `0x56` | 155 ms | 56 | 14 ms | 1 | `801A55/6D` |
| `0x67` | 44 ms | 7 | 5 ms | 0 | – |
| `0x01` | 46 ms | 3 | 45 ms | 3 | `93090A/AF`, `930910/AF`, `9309C4/A8` |
| `0x29` | 29 ms | 0 | 30 ms | 0 | – |
| `0x78` | 808 ms | 286 | 18 ms | 0 | – |
| `0x0d` | 990 ms | 146 | 21 ms | 1 | `80177C/6D` |
| `0x35` | 23 ms | 9 | 11 ms | 0 | – |
| `0x6d` | 416 ms | 150 | 13 ms | 0 | – |
| `0x72` | 386 ms | 265 | 16 ms | 4 | `030101/2C`, `030181/2C`, `804842/6C`, `E58468/2C` |
| `0x63` | 268 ms | 113 | 21 ms | 3 | `E1C440/68`, `E1C603/68`, `031782/2F` |
| `0x61` | 304 ms (pending first) | 41 | 10 ms | 2 | `B7F325/28`, `03178A/6D` |
| `0x60` | 371 ms | 125 | 39 ms | 2 | `E11460/28`, `B7F668/28` |

Total real faults: 53

`0x06` did not answer either read (it dozes; BmwCoder saw the same). `0x19` answered the `0xFF` read, but only with
"not completed" records, and dozed during the `0x0D` read.

### Findings

- **Mask `0x0D` is honoured by every unit that answered.** It returned exactly the real faults (53 across 11 units),
  and faster: at most 405 ms (`0x40`, with "response pending" first).
- **Unknown addresses:** the gateway rejects some at once with `0x0043` (`0x11`, `0xA0`). Others it acknowledges
  (`0x0002`) and then stays silent (`0x20`, `0x30`, `0x44`, `0xEF`), exactly like a dozing unit. So `--probe-all`
  can't tell "not fitted" from "asleep" there, and each such address costs the full probe timeout.
- **Status bytes seen on real faults:** `0C 0D 0F 24 28 2C 2F 4C 68 6C 6D A8 AF ED`.

### Fixes (test-first)

- `UdsClient.ReadDtcsAsync` asks `19 02 0D` (`StoredFaultMask`) and drops records without those bits, because units
  don't all filter. Tests: `ReadDtcs_TwoRecords_ParsesCodesAndStatus` (request bytes),
  `ReadDtcs_UnitIgnoresMask_RecordsWithoutFaultBitsAreDropped`.
- `HealthCheckOptions.ProbeTimeout` is now 1 s (was 250 ms). Test: `ProbeTimeout_DefaultsToOneSecond`.

### Re-check with the fixed build (same session)

`diag scan --probe-all` with discovery (no `--host`), Wi-Fi on:

1. **Mask `0x0D` + 1 s probe:** 19 units, 51 faults in 35 s. **Missing: `0x01` (3 faults, 2 active) and `0x0D`
   (1 active).** Both are below `0x10`, and the probe started at `0x10` (the range in the research doc).
   **Fix (test-first):** probe `0x01`–`0xEF` (except `0xDF`). Tests: `ProbeAll_FindsUnitsBelow0x10`,
   `ProbeAll_SkipsFunctionalAddress0xDF_AndPackAddresses` (range updated).
2. **With the fix: 23 units, 58 faults in 39 s, exit 0.** It found every unit with faults from the raw read, plus
   `0x86` (2 faults) and `0x30` (3 faults), which the gateway's `22 3F 07` list doesn't name. `0x30` had been
   "acknowledged, then silent" an hour earlier, so a silent address can be a sleeping unit.

Faults per unit in the final scan: `0x10` 6, `0x01` 3, `0x0D` 1, `0x12` 2, `0x1C` 17, `0x30` 3, `0x40` 12, `0x56` 1,
`0x60` 2, `0x61` 2, `0x63` 3, `0x72` 4, `0x86` 2.

### Still open

- The research doc's "ECUs `0x10–0xEF`" is wrong for the F36. Correct it in `docs/research/bmw-diagnostic-tools.md`.
- **Module list from the gateway (`22 3F 07`)** instead of probing 0x10–0xEF. It's faster and doesn't confuse
  "asleep" with "not fitted", but the identifier comes from SGBD documentation (via BmwCoder). That's a clean-room
  decision for the owner; proposed for plan 05.
- **G30:** the whole scan.
