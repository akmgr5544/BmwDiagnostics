---
name: drivecheck-design
description: Use for any UI, XAML, theme, mockup, icon, button, colour, spacing or design question in this project (the DriveCheck Avalonia app). Not for cloning other apps.
---

# DriveCheck design

Load this before touching anything in `src/Diag.App/` views, `src/Diag.App/Theme/`, `docs/design/` or the mockups.

## Read order
1. `docs/design/DESIGN.md` (principles, buttons, icons, spacing, wording, the 13 screens).
2. `docs/design/tokens.md` (colour values, shape, type). Machine copy: `docs/design/tokens.json`.
3. The matching `docs/design/screens/NN-*-light.png` and `-dark.png`. Open them with Read.

## Kit: use only what exists in `src/Diag.App/Theme/`
- Buttons: `Classes="primary"`, `"secondary"`, `"quiet"`, `"danger"`. Add `compact` for 36 px high (default 44). Icon on a button: `theme:ButtonIcon.Key="Check"` (resolves `Icon.Check`).
- Cards and pills: `Border.card`; `Border.pill` plus one of `ok`, `warn`, `stop`, `info`.
- Icons: `theme:Icon` with `Key` and `Size`; geometries `Icon.*` in `Icons.axaml`. Add a missing Lucide icon there in the same style.
- Colours: `{DynamicResource Brush.*}` (Bg, Surface, Border, BorderStrong, Text, Muted, MutedDisabled, Accent, AccentFill, AccentSoft, OnAccent, Ok, OkSoft, Warn, WarnSoft, Stop, StopSoft, StopFill).
- Spacing: `Space.1` to `Space.6` (4, 8, 12, 16, 24, 32).

## Never
- A hex colour, a literal font or a new corner radius in a view.
- A new button shape, size or a default grey Avalonia button. Use one of the four kinds.
- A second font (Inter only) or a non-Lucide icon.
- The look, names or logos of the reference files in `docs/design/reference/` (inspiration only).
- "Abort" or "Fault" dialogs. Every error says cause, whether the car is safe, next step.
- Danger buttons anywhere except the final confirm of an action that changes the car.

## After any token or UI change
1. `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json` must pass.
2. `dotnet test tests/Diag.App.Tests --filter ThemeTests` must pass.
3. Run the app (or render the view) and compare with the matching PNG in both themes.
4. If a token changed, update `tokens.json`, `tokens.md` and the `Theme/Tokens.*.axaml` files, which are kept in step with tokens.json by hand (ThemeTests checks the names), together.

## Clean-room and branding
- Product name is DriveCheck. Do not put BMW, ISTA or any carmaker's name, logo or roundel into the UI or branding.
- Never add vendor-owned files or data to the repo; follow the hard rules in `CLAUDE.md` (no git commands).
- Screens 09 to 13 are designed, not built. Service function steps in 11 to 13 are EXAMPLES; real procedures only from entries verified on real cars.
- `replica-design` is for cloning other apps; do not use it here.
