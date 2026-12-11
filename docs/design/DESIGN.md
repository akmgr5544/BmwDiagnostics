# DriveCheck design

The one design document for the desktop app. Values live in `tokens.json` (see `tokens.md`); mockups are `drivecheck.fig` and `screens/*.png`; the code kit is `src/Diag.App/Theme/`. If these disagree, fix them together.

## 1. Principles

- Calm. Quiet colour, lots of space, no alarm unless the car needs it.
- Plain words. "Problems", not "DTC memory". Fault codes are shown, but second to the plain-language name.
- One main action per screen. One primary button; everything else is secondary or quiet.
- Safe by default. Reading is free. Anything that changes the car goes through the safety gate and is logged.

## 2. Screens (13, in `screens/`, light and dark, 1280 x 800)

| No. | Screen | One line |
|---|---|---|
| 01 | Connect | Find the adapter and the car; cable hints; demo car card. |
| 02 | Car overview | Car name, "Run health check", three summary cards, quick actions. |
| 03 | Health check report | Result of the scan in plain words, grouped by importance. Built (plan 04-2): ready, running, report and stopped states. |
| 04 | Problem detail | One problem: what it means, how urgent, what to do; code secondary. Built (plan 04-2). |
| 05 | Clear codes result | What was cleared, the re-check, and what is still there. |
| 06 | Safety check | Preconditions with ticks, "what will happen", danger button, Cancel. |
| 07 | Service | Service reminders and resets with their preconditions. |
| 08 | Settings | Theme, language, units, log folder. |
| 09 | Live data | Readings as cards and simple gauges. Designed, not built yet. |
| 10 | Service functions | Grouped list of guided functions with Start buttons. Designed, not built yet. |
| 11 | Service function checks | Preconditions before a function starts. Designed, not built yet. |
| 12 | Service function running | Stepper, warning banner, step list, "Stop safely". Designed, not built yet. |
| 13 | Service function result | What was done and the car's state. Designed, not built yet. |

Screens 11 to 13 show EXAMPLE steps (an "Example steps" pill marks them). Real procedures come only from entries verified on real cars; until one exists the app shows "Coming later".

## 3. Shell

- Window 1280 x 800: sidebar 240 wide, main area 1040. Base grid 4 px.
- Sidebar, top to bottom: logo (pulse icon in an accent rounded square) and "DriveCheck"; the car card; navigation: Overview, Health check, Problems, Live data, Service, Settings.
- Car card: car icon, car name, status dot with status text, chevron. Its menu holds Disconnect. Idle state: "Not connected" with "Press Look for my car" and an amber dot, no menu. The old green connection box is gone.
- Selected nav item: accentSoft fill, accent text. Disabled nav items (no car yet) use `MutedDisabled`.
- Demo car on Connect: a small card that explains what the demo is, with a full-width secondary button "Start the demo car".
- Quick actions on Overview: a row of regular secondary buttons, each with an icon.

## 4. Tokens in words

Full values and the contrast table: `tokens.json`, `tokens.md`. Roles:

- Surfaces: `bg` (page), `surface` (cards), `border` (hairlines), `text`, `muted` (secondary text).
- `accent` for text, icons and the selected nav item; `accentFill` is the fill of the primary button (white label, 4.5:1); `accentSoft` for selected and info backgrounds.
- Status: `ok`, `warn`, `stop`, each with a `...Soft` background. `stopFill` is the danger button fill.
- `mutedDisabled`: hint and disabled text. `borderStrong`: outline of secondary buttons and the car card (3:1).
- Type: Inter only, weights 400, 500, 700. Page headline 30/700, hero title 22/700, body 15/400, small 13/400, button label 15/500.
- Shape: card radius 16, button radius 12, pill fully round. Card padding 24.
- Views use theme brushes (`Brush.*`) only, never hex values. Every text pair must pass 4.5:1; run `contrast.py` after any token change.

## 5. Buttons

One shape language: radius 12, icon 18 px at the left, gap 8. Two sizes: regular 44 high, compact 36 high. No others.

| Kind | Look | Use |
|---|---|---|
| primary | `accentFill`, white label | The one main action on a screen. |
| secondary | `surface` fill, 1.5 px `borderStrong` outline, soft shadow | Cancel, Try again, quick actions, Start, demo car. |
| quiet | No fill or outline, accent label | Links and low-weight actions. |
| danger | `stopFill`, white label | Only the final confirm of an action that changes the car. |

States for every kind: rest, hover, pressed, focus ring (2 px accent, 2 px offset), disabled. Never a global 50% opacity.

- Disabled primary and danger: `Brush.Border` fill with `Brush.Muted` label (`MutedDisabled` fails 4.5:1 on that fill).
- Disabled secondary: `Bg` fill, `Border` outline, `MutedDisabled` label.
- A disabled button that has a reason shows the reason as text beside it.
- Note: the mockup file shows `MutedDisabled` on the disabled "Start the pump" button; the code uses `Muted` there.

## 6. Icons

Lucide (ISC licence), 24 px grid, 1.75 px stroke, as geometry resources `Icon.*` in `Theme/Icons.axaml`. Colour comes from the surrounding foreground. Default 20 px; 18 px inside buttons (`ButtonIcon.Key`).

In the kit now: LayoutDashboard, Activity, TriangleAlert, Wrench, Settings, ShieldCheck, CircleHelp, Lock, Check, Play, Eraser, RotateCcw, BatteryCharging, BatteryMedium, Droplet, Plug, Cable, Search, Unplug, Car, ChevronDown, Gauge, CircleCheck, OctagonAlert, WifiOff, ChevronRight, Download, RefreshCw, ArrowLeft, Copy. Other icons in the mockups (steering wheel, timer, info, x-circle) are added to `Icons.axaml` when their screen is built, in the same style.

## 7. Spacing

A 4 px scale: `Space.1` 4, `Space.2` 8, `Space.3` 12, `Space.4` 16, `Space.5` 24, `Space.6` 32. No other values in views. Gap between cards 24; between steps and quick actions 12. If a mockup sits off the scale, use the nearest step.

Exceptions from the mockups (kept as approved): page margin 40 (`Margin 40,40,40,32`) and card padding 20 on the Connect help cards (hints and network cards).

## 8. States and feedback

- Every screen has loading, empty, error and success states, not just the happy one.
- Scans show progress per control unit and can be cancelled.
- Colour is never the only signal: pair it with an icon and a word.
- Pills (`ok`, `warn`, `stop`, `info`) label status; the status dot sits beside text, never alone.

## 9. Wording

From `docs/research/ista-p-user-pain-points.md`:

- Every error says the cause, whether the car is safe, and the next step.
- When we stop: "Stopped safely. Nothing was written."
- No generic "Abort" or "Fault" dialogs. Name the action ("Stop safely") and say what happens.
- Plain-language name first, fault code secondary and smaller.
- Connection hints say "use the cable, not Wi-Fi".
- Where data is not readable on this car yet: "not available for this car yet".

## 10. Deliberately different from the tools we replace

- Nothing to install or sync before the first scan; Connect is a short checklist.
- Cable and adapter state is always visible in the car card.
- Single actions per card instead of whole-car runs.
- A visible "what will happen" panel and precondition ticks before every write; the button stays off until all pass.
- Light and dark themes, plain labels, codes secondary.

## 11. Reference files

`docs/design/reference/` holds three outside design write-ups (from awesome-design-md, MIT). They are for tone, density and typography only. Never copy a brand name, logo or look, and never use another brand's name or marks for DriveCheck.

## Kit pieces added with screens 03 and 04 (plan 04-2)

- Pills (`Border.pill` plus `ok`, `warn`, `stop` or `info`) now style their label text too (size, weight and colour per kind), so a view puts a plain `TextBlock` inside.
- `Border.serious` (add `warn`, `stop` or `info`): the "How serious is it?" band on the Problem detail.
- `Border.badge`: the small round number on the "Common causes" list.
- The report rows are flat full-width buttons (`Button.row`, defined in `HealthCheckView.axaml`, used only inside the report card); it is a list row, not a new button kind.
