# Design tokens (from the approved mockups)

Source: `docs/design/drivecheck.fig`, read through OpenPencil 0.18.0 on 2026-12-08. The machine-readable copy is `tokens.json`; the theme in `src/Diag.App/Theme/` is built from it (plan 04-1, Task 6).

## Screens

`docs/design/screens/` holds one PNG per screen and theme (1280 x 800). Numbers and names are the mockup's own:
01 Connect, 02 Car overview, 03 Health check report, 04 Problem detail, 05 Clear codes result, 06 Safety check (before we clear), 07 Service, 08 Settings.

## Colours

| Token | Light | Dark |
|---|---|---|
| `bg` | #F5F6F8 | #0F1217 |
| `surface` | #FFFFFF | #171B22 |
| `border` | #E3E6EB | #2A303A |
| `text` | #14181F | #E8EBF0 |
| `muted` | #5B6472 | #9AA3B2 |
| `accent` | #2F5BEA | #5B82F5 |
| `accentSoft` | #EAF0FF | #1C2742 |
| `onAccent` | #FFFFFF | #FFFFFF |
| `ok` | #1F9D55 | #3CC47C |
| `okSoft` | #E7F6EE | #14301F |
| `warn` | #B87400 | #E6A93A |
| `warnSoft` | #FFF4DC | #33270F |
| `stop` | #D64545 | #F06A6A |
| `stopSoft` | #FDECEC | #3A1A1A |

`onAccent` is not overridden in the dark mockup, so dark uses the same white.

## Shape and layout

- Corner radius: card 16, button 12, pill 20 (fully round).
- Window frame 1280 x 800: sidebar 240 wide, main area 1040 wide. Base grid 4 px.
- Spacing most used: gap 12, padding 12; card padding 24, gap between card items 16. A few values sit off the 4 px grid (gaps 2, 6, 10, 14; paddings 3, 9, 10, 11, 13, 14, 18); use the nearest value unless the screen image shows otherwise.

## Type

Inter only. Weights 400, 500, 700. Sizes 12, 13, 14, 15, 16, 18, 20, 22, 30.
Roles read from the Overview hero: page title 22 / 700; body 15 / 400 with 22 px line height; small and muted text 13 / 400; button label 16 / 400. Take other roles from the screen images.

## Notes for the builder

- The mockup shows data the app can't read on a real car yet (car name and model, year, kilometres, "Next service", "Battery 12.6 V"). The app shows "not available for this car yet" there (design spec §5.1); the mockup layout stays the guide.
- The safety-check screen (06) has a five-step stepper: Read codes, Safety check, Clear, Re-check, Results (plan 04-3).
