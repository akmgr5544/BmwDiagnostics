# Design tokens (from the approved mockups)

Source: `docs/design/drivecheck.fig`, read through OpenPencil 0.18.0 on 2026-12-08. The machine-readable copy is `tokens.json`; the theme in `src/Diag.App/Theme/` is built from it (plan 04-1, Task 6).

## Screens

`docs/design/screens/` holds one PNG per screen and theme (1280 x 800). Numbers and names are the mockup's own:
01 Connect, 02 Car overview, 03 Health check report, 04 Problem detail, 05 Clear codes result, 06 Safety check (before we clear), 07 Service, 08 Settings, 09 Live data, 10 Service functions, 11 Service function checks, 12 Service function running, 13 Service function result.

## Colours

| Token | Light | Dark |
|---|---|---|
| `bg` | #F5F6F8 | #0F1217 |
| `surface` | #FFFFFF | #171B22 |
| `border` | #E3E6EB | #2A303A |
| `text` | #14181F | #E8EBF0 |
| `muted` | #5B6472 | #9AA3B2 |
| `accent` | #2F5BEA | #6A8FF7 |
| `accentSoft` | #EAF0FF | #1C2742 |
| `onAccent` | #FFFFFF | #FFFFFF |
| `ok` | #167A41 | #3CC47C |
| `okSoft` | #E7F6EE | #14301F |
| `warn` | #8F5A00 | #E6A93A |
| `warnSoft` | #FFF4DC | #33270F |
| `stop` | #B93131 | #F06A6A |
| `stopSoft` | #FDECEC | #3A1A1A |
| `accentFill` | #2F5BEA | #3F66E0 |
| `mutedDisabled` | #666E7A | #8A93A2 |
| `borderStrong` | #868F9F | #5D6776 |
| `stopFill` | #B93131 | #C84444 |

`accentFill` is the fill of the blue primary button (white label, 4.5:1); `stopFill` the fill of the red danger button (white label, 4.5:1); `mutedDisabled` is disabled and hint text (4.5:1 on surface, bg and accentSoft); `borderStrong` is the outline of secondary buttons and the car card (3:1 on surface and bg). Light `ok`, `warn` and `stop` were darkened so they reach 4.5:1 as text. Run `.claude/skills/drivecheck-design/contrast.py docs/design/tokens.json` to check every pair.

`onAccent` is not overridden in the dark mockup, so dark uses the same white.

## Shape and layout

- Corner radius: card 16, button 12, pill 20 (fully round).
- Window frame 1280 x 800: sidebar 240 wide, main area 1040 wide. Base grid 4 px.
- Spacing most used: gap 12, padding 12; card padding 24, gap between card items 16. A few values sit off the 4 px grid (gaps 2, 6, 10, 14; paddings 3, 9, 10, 11, 13, 14, 18); use the nearest value unless the screen image shows otherwise.

## Type

Inter only. Weights 400, 500, 700. Sizes 12, 13, 14, 15, 16, 18, 20, 22, 30.
Roles read from the Overview hero: page title 22 / 700; body 15 / 400 with 22 px line height; small and muted text 13 / 400; button label 15 / 500. Take other roles from the screen images.

## Notes for the builder

- The mockup shows data the app can't read on a real car yet (car name and model, year, kilometres, "Next service", "Battery 12.6 V"). The app shows "not available for this car yet" there (design spec §5.1); the mockup layout stays the guide.
- The safety-check screen (06) has a five-step stepper: Read codes, Safety check, Clear, Re-check, Results (plan 04-3).
