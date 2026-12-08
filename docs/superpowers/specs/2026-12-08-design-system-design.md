# DriveCheck design system: design

Status: DRAFT for approval. Written 2026-12-08. Evidence from `docs/research/ista-p-user-pain-points.md` is in section 5.

## 1. Intent: what and why

The app replaces BMW's ISTA-P / ISTA+ for owners and small workshops. The first build of the desktop app (plan 04-1) did not look like the approved mockups and its buttons, icons and spacing were inconsistent. The cause is structural, not taste:

- The only project design skill, `replica-design`, is for cloning an app (reads `replica/recon.md`, writes CSS/Tailwind). It does not fit an Avalonia app.
- Nothing tells Claude to read `docs/design/` before UI work, so the mockups, `tokens.json` and the theme drift apart.
- `Theme/Styles.axaml` has one button style (`Button.primary`). Every other button is Avalonia's default grey one.
- No icon set, no disabled-state rule, no spacing scale in code.
- Three BMW/Tesla reference files pull the look toward other brands.

Goal: one clean, project-owned design setup, so any UI work Claude does matches the mockups and one system.

## 2. Goals, non-goals, anti-goals

Goals
- One source of truth: `docs/design/DESIGN.md` (principles, tokens, components, states, wording).
- One button system: same height, radius, icon slot and states everywhere.
- Lucide icons everywhere the mockups show icons.
- All text pairs at WCAG AA (4.5:1), checked by a script.
- A project skill and a CLAUDE.md rule so UI work always starts from the design files.
- Keep what ISTA users like, redesign what they dislike (evidence in section 5).

Non-goals
- New screens or features. Screen content stays as in the approved mockups unless a mockup is wrong.
- Windows styling (macOS first, as in the desktop-app spec).

Anti-goals (a failure even if it works)
- Looking like BMW, M or Tesla, or using their names, roundel, stripes or fonts.
- A second set of tokens that differs from `tokens.json`.
- A skill so long that Claude skims it.

## 3. Constraints

- Avalonia 11, XAML, Fluent base. No web CSS. Inter font, open icon set only (Lucide, ISC licence).
- CLAUDE.md hard rules apply: no git commands, clean-room, no BMW/ISTA in branding.
- `Tokens.*.axaml` are generated from `tokens.json`; change the tokens, then regenerate.

## 4. Approaches considered (chosen: A)

- **A. Design system first, then code (chosen).** Research, then `DESIGN.md`, updated mockups, the skill and rule, a component kit in `Theme/`, then fix the 12 listed issues using the kit. Slowest, but stops drift.
- B. Fix the 12 issues now, document later. Faster, but drifts again on the next screen.
- C. Redesign everything in the mockups first, code later. Most freedom, no running app for a while.

## 5. Evidence: what ISTA users like and dislike

Source: `docs/research/ista-p-user-pain-points.md` (public forums and reviews, quotes linked there). Evidence is strong for setup, speed and connection pain, thin for visual complaints (dark mode, HiDPI, wording: unverified, to test with real users). Several owner-app points come from a competitor's blog and are flagged there.

| Finding | Design rule in DriveCheck |
|---|---|
| Install is huge and fragile (VM checks, hardware lockouts, versions) | Already solved by the product: no BMW data to install. First-run Connect screen is a short checklist. |
| Wi-Fi vs cable and bad-IP errors break sessions | Connect screen says "use the cable, not Wi-Fi"; sidebar connection box always shows adapter and link; a red state carries a "Fix this" action. |
| Slow, all-ECU reads with no feedback | Scans show progress per module, can be cancelled, and never block on a server. |
| Errors say "do not proceed" with no recovery | Every error states cause, whether the car is safe, and the next step. Wording rule in `DESIGN.md`: "Stopped safely. Nothing was written." |
| Fear of failed writes, no visible undo | The guarded-write flow (plan 03) stays: preflight, "what will change", backup, confirm, log. Danger button is only used there. |
| All-or-nothing workflow | Single actions per card (clear codes, reset service) rather than whole-car runs. |
| Owner apps: hidden subscriptions, no cancel | No pricing UI yet; rule recorded for the launch plan: price and cancel visible in the app. |
| Owner apps: bland UI, German expert labels | Plain-language labels, an own look (cards, icons, light and dark), codes kept secondary. |

Keep (users value these): guided, structured fault-finding; readable fault text; one-tap service reset and battery registration with a precondition list; per-step progress log; backups before change; customisable live dashboards (later).

## 6. The design

### 6.1 Files

| File | Role |
|---|---|
| `docs/design/DESIGN.md` | The one design document: principles, tokens in words, components, states, wording rules, what is deliberately different from ISTA. |
| `docs/design/tokens.json` | Machine-readable values. Source for the theme. Gets the contrast fixes in 6.4. |
| `docs/design/drivecheck.fig` + `screens/` | Mockups. Updated for the changed screens, then re-exported. |
| `docs/design/reference/` | The three BMW/Tesla files move here. They are marked "inspiration only, never copy". |
| `.claude/skills/drivecheck-design/` | The project design skill (6.6). |
| `src/Diag.App/Theme/` | The component kit (6.2, 6.3, 6.5). |

### 6.2 Button system

One shape language: radius 12, 1.5 px border on secondary, icon 18 px at the left, gap 8, label 15/500. Heights are fixed, not padding-driven.

| Kind | Look | Use |
|---|---|---|
| `primary` | accent fill, white label | the one main action per screen |
| `secondary` | surface fill, border, text colour | Cancel, Try again, Disconnect, demo car, quick actions |
| `quiet` | no fill or border, accent label | links and low-weight actions |
| `danger` | stop fill, white label | only inside the safety gate (clear codes) |

`secondary` has a 1.5 px `borderStrong` outline (3:1 against the background), a small shadow and a hover lift, so it cannot be mistaken for a label. Sizes: `regular` 44 px high, `compact` 36 px high. No other sizes. States for every kind: rest, hover, pressed, focus ring (2 px accent, 2 px offset), disabled. Disabled = softer fill and muted label at readable contrast, never a global 50% opacity. Disabled buttons that explain why show the reason as text next to them, as the app already does.

### 6.3 Icons

Lucide icons as `StreamGeometry` resources in `Theme/Icons.axaml`, drawn with 1.75 px strokes, 20 px default, colour from the surrounding foreground. An `Icon` control or style takes the key name. Needed now: layout-dashboard, activity (logo and Health check), triangle-alert, wrench, settings, shield-check, lock, check (step done), play, eraser, rotate-ccw, battery-charging, droplet, plug, cable, search. Logo is the `activity` pulse in an accent rounded square, as in the mockup.

### 6.4 Colour and contrast

Keep the mockup palette and hue. Fix only failing pairs, by darkening text colours in `tokens.json`:

| Pair | Now | New | Ratio |
|---|---|---|---|
| light `warn` on `warnSoft` (DEMO banner) | #B87400 (3.47) | #8F5A00 | 5.30 |
| light `ok` on `okSoft` (cable detected) | #1F9D55 (3.13) | #167A41 | 4.83 |
| light `stop` on `stopSoft` (no cable) | #D64545 (3.83) | #B93131 | 5.18 |
| light `stop` on `surface` (connect error) | #D64545 (4.38) | #B93131 | 5.92 |
| dark white on `accent` button | #5B82F5 (3.53) | new `accentFill` #3F66E0 | 5.01 |

New tokens `borderStrong` (#8A93A2 light, #5B6574 dark) and `mutedDisabled`, and `accentFill` (button fills): light #2F5BEA, dark #3F66E0. `accent` stays for text, icons and the selected sidebar item. Disabled sidebar text and disabled buttons get an explicit readable colour from `muted`, checked at 4.5:1. `contrast.py` for this project (new, in the skill folder) checks every text pair in both themes and is run after any token change.

### 6.5 Spacing and layout

A 4 px scale in code: 4, 8, 12, 16, 24, 32 as `Space.*` resources; no other values in views. Gap between cards 24; steps and quick actions 12. Card radius 16, card padding 24, as the mockup.

### 6.6 The project skill

`.claude/skills/drivecheck-design/SKILL.md`, short. It says: before any UI work read `DESIGN.md`, `tokens.md`, and the matching screen PNGs; use only kit styles (`Button.primary|secondary|quiet|danger`, `Border.card`, `Border.pill`, `Icon`); never add a hex colour, a new button shape or a font in a view; after UI work run the contrast script and render the screen to compare with the mockup. It also names the clean-room and branding rules. A line in CLAUDE.md makes loading it mandatory for UI work and says `replica-design` is not used here.

### 6.7 Fixing the 12 issues

Mapped to the kit: 1 icons, 2 disabled text, 3 secondary button, 4 spacing, 5 and 6 card icons and quick-action buttons, 7 card detail lines where the data exists (else the existing "not available" text), 8 unchanged by design, 9 contrast table, 8b (added after the preview review, user's choices): the green sidebar box and its Disconnect button are replaced by a car card at the top of the sidebar (car icon, name, status dot and text, chevron) whose menu holds Disconnect; the demo-car button becomes a small explaining card with a full-width secondary button "Start the demo car"; quick actions stay a row of regular secondary buttons with icons and the strong outline. 10 idle status wording "Not connected / Press Look for my car", 11 status dot, 12 separate hints card for "car found but connect failed". Each lands as a small step in the implementation plan, with a screenshot compared to the mockup.

## 7. Left to the builder

- Exact Avalonia template tweaks for hover and focus.
- Whether `Icon` is a control or an attached-property style.
- Spacing tidy-ups inside the screens, using the nearest scale value.

## 8. Order of work (one plan)

1. Research file lands (running).
2. `DESIGN.md`, `tokens.json` fixes, regenerate theme.
3. Update mockups (OpenPencil) for changed screens and re-export.
4. Skill, CLAUDE.md line, move reference files.
5. Component kit: buttons, icons, spacing, disabled states.
6. Apply to Connect, Overview and the shell; compare to mockups.
