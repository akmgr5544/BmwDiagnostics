# DriveCheck design system Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** One project-owned design setup (document, tokens, skill, component kit) so the Avalonia app matches the approved mockups, and the 12 reported look-and-feel issues are fixed with it.

**Architecture:** `docs/design/DESIGN.md` is the written source of truth; `tokens.json` stays the machine source and `Theme/Tokens.*.axaml` mirror it. A component kit in `src/Diag.App/Theme/` (buttons, icons, spacing) is the only place shapes, sizes and colours are defined; views use kit classes only. A short project skill makes Claude read the design files first.

**Tech Stack:** Avalonia 12.2.1 (Fluent, compiled bindings), Inter, Lucide icons (ISC licence) as path geometry, xUnit + Avalonia.Headless, Python 3 (contrast script only).

**Spec:** `docs/superpowers/specs/2026-12-08-design-system-design.md` (evidence: `docs/research/ista-p-user-pain-points.md`).

## Global Constraints

- **No git commands** (CLAUDE.md). There are no commit steps; each task ends by listing its changed files.
- Clean-room: no BMW files; no "BMW"/"ISTA" or roundel in product text; the three `reference-*.DESIGN.md` files are inspiration only.
- Avalonia only: no web CSS. Font Inter only. Icons Lucide only (add `third_party_licenses/lucide.LICENSE`).
- Every text/background pair in both themes is at least 4.5:1.
- Button kinds `primary`, `secondary`, `quiet`, `danger`; sizes `regular` 44 px and `compact` 36 px high; corner radius 12; icon 18 px at the left, gap 8; label 15 / weight 500. No other button shapes or sizes.
- Spacing scale `Space.*` = 4, 8, 12, 16, 24, 32. Card radius 16, card padding 24, gap between cards 24, steps and quick actions 12.
- Colours only through `Brush.*` resources; no hex in views.
- Window min size stays 1000 x 640.
- All visible text from `Strings.resx` via `res:Text` (existing pattern).
- Tests run with `dotnet test tests/Diag.App.Tests --filter <name>`; the full suite (411 tests at last count) must stay green.

## Review Focus

1. Long or translated labels in a button or card at the 1000 px minimum width: text wraps or trims, never overlaps the icon or clips the button (tested on Connect and Overview, Task 5 and Task 7).
2. Disabled controls in both themes stay readable (4.5:1 for label on its own background) and still look disabled (Task 3).
3. An unknown icon key does not crash the window; it renders nothing and the label still shows (Task 2).
4. Keyboard focus is visible on every button kind in both themes (Task 3).
5. `tokens.json` and `Tokens.*.axaml` drifting apart (existing `ThemeTests` extended in Task 1).

---

### Task 1: Tokens and contrast

**Files:**
- Modify: `docs/design/tokens.json`, `docs/design/tokens.md`, `src/Diag.App/Theme/Tokens.Light.axaml`, `src/Diag.App/Theme/Tokens.Dark.axaml`
- Create: `.claude/skills/drivecheck-design/contrast.py`
- Test: `tests/Diag.App.Tests/Theme/ThemeTests.cs`

**Interfaces:**
- Produces: resources `Brush.AccentFill`, `Brush.MutedDisabled`, `Brush.BorderStrong` in both themes; changed values below. Later tasks use these names.

New values (light / dark): `warn` #8F5A00 / unchanged; `ok` #167A41 / unchanged; `stop` #B93131 / unchanged; `accentFill` #2F5BEA / #3F66E0; `mutedDisabled` #6B7380 / #8A93A2 (check each reaches 4.5:1 on `surface`, `bg`, `accentSoft`; adjust the lightness only, keep the hue); `borderStrong` #8A93A2 / #5B6574 (outline of secondary buttons and the car card; must reach 3:1 against `surface` and `bg`, adjust lightness only).

- [ ] **Step 1: Extend `ThemeTests` (failing).** Add `accentFill`, `mutedDisabled` and `borderStrong` to `Names`. Add `[AvaloniaTheory] Tokens_TextPairsReachAA(theme)` asserting `Contrast >= 4.5` for: text/bg, text/surface, muted/bg, muted/surface, mutedDisabled/surface, mutedDisabled/bg, accent/surface, accent/accentSoft, ok/okSoft, warn/warnSoft, stop/stopSoft, stop/surface, onAccent/accentFill; and `borderStrong` vs `surface` and vs `bg` >= 3.0. Add a test that `tokens.json` contains every name in `Names` for both themes.
- [ ] **Step 2: Run** `dotnet test tests/Diag.App.Tests --filter ThemeTests`. Expected: FAIL (missing tokens, failing pairs).
- [ ] **Step 3: Edit `tokens.json`, both `Tokens.*.axaml`, and the colour table in `tokens.md`** with the new and changed values. Keep the generated-file header comment.
- [ ] **Step 4: Write `contrast.py`**: `python3 contrast.py docs/design/tokens.json` prints each pair and ratio for both themes (same pair list as Step 1) and exits 1 if any is below 4.5.
- [ ] **Step 5: Run** `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json` (expected exit 0) and the ThemeTests filter (expected PASS).

Report changed files.

### Task 2: Icons

**Files:**
- Create: `src/Diag.App/Theme/Icons.axaml`, `src/Diag.App/Theme/Icon.cs`, `third_party_licenses/lucide.LICENSE`
- Modify: `src/Diag.App/App.axaml` (merge `Icons.axaml` into `Application.Resources`)
- Test: `tests/Diag.App.Tests/Theme/IconTests.cs`

**Interfaces:**
- Produces: `public sealed class Icon : Control` in `Diag.App.Theme` with styled properties `string Key`, `double Size` (default 20), `IBrush? Foreground` (inherits). Renders the geometry resource `Icon.<Key>` with a 1.75 px round-capped, round-joined stroke in `Foreground`, scaled from Lucide's 24 x 24 grid to `Size`. Unknown key renders nothing.
- Resource keys (`StreamGeometry`, from Lucide SVGs; circles, rects and lines converted to path data): `Icon.LayoutDashboard`, `Icon.Activity`, `Icon.TriangleAlert`, `Icon.Wrench`, `Icon.Settings`, `Icon.ShieldCheck`, `Icon.Lock`, `Icon.Check`, `Icon.Play`, `Icon.Eraser`, `Icon.RotateCcw`, `Icon.BatteryCharging`, `Icon.Droplet`, `Icon.Plug`, `Icon.Cable`, `Icon.Search`.

- [ ] **Step 1: Write failing tests**: `Icon_WithKnownKey_HasDesiredSizeEqualToSize` (Size 18 gives 18 x 18); `Icon_WithUnknownKey_DoesNotThrowAndRendersNothing`; `Icons_EveryNamedKeyIsDefinedAsStreamGeometry` (loop over the 16 keys above via `Application.Current.TryGetResource`).
- [ ] **Step 2: Run** `--filter IconTests`. Expected: FAIL.
- [ ] **Step 3: Add the 16 geometries** to `Icons.axaml` from the Lucide SVG sources and add the licence text file.
- [ ] **Step 4: Implement `Icon`** (override `MeasureOverride` and `Render`). Look the geometry up with `this.TryFindResource`.
- [ ] **Step 5: Run** `--filter IconTests`. Expected: PASS. Run the app once (`dotnet run --project src/Diag.App`) only after Task 5; no visual check here.

Report changed files.

### Task 3: Buttons and spacing

**Files:**
- Create: `src/Diag.App/Theme/Spacing.axaml`, `src/Diag.App/Theme/ButtonIcon.cs`
- Modify: `src/Diag.App/Theme/Styles.axaml` (replace `Button.primary` block), `src/Diag.App/App.axaml` (merge `Spacing.axaml`)
- Test: `tests/Diag.App.Tests/Theme/ButtonStyleTests.cs`

**Interfaces:**
- Produces: classes `primary`, `secondary`, `quiet`, `danger` (kind), and `compact` (size; default is regular) on `Button`. Resources `Space.1`..`Space.6` as `double` (4, 8, 12, 16, 24, 32). Attached property `ButtonIcon.Key` (string) on `Button`: when set, the button shows an `Icon` (18 px) left of the content with an 8 px gap, in the button's foreground.
- Kind look: primary = `Brush.AccentFill` fill, `Brush.OnAccent` label; secondary = `Brush.Surface` fill, 1.5 px `Brush.BorderStrong`, a small shadow (0 1 2, soft), `Brush.Text` label; hover = `Brush.AccentSoft` fill, `Brush.Accent` border and label; quiet = no fill or border, `Brush.Accent` label; danger = `Brush.Stop` fill, white label (check white on `Brush.Stop` is >= 4.5:1 in both themes, else add `Brush.StopFill` to Task 1 tokens).
- States: hover (fill shifts one step), pressed, focus (2 px `Brush.Accent` ring, 2 px offset), disabled (own readable colours from `Brush.MutedDisabled` and `Brush.Border`/`Brush.Surface`, never Opacity on the whole button).

- [ ] **Step 1: Write failing tests** in `ButtonStyleTests` (render each button in a headless `Window`, both themes): `Buttons_AllKindsHaveRegularHeight44` (all four kinds measure 44 high with a one-line label); `Buttons_CompactIs36High`; `Buttons_AllKindsHaveCornerRadius12`; `Button_WithIconKey_ShowsIconLeftOfLabel` (an `Icon` 18 x 18 whose bounds end 8 px before the label); `DisabledButton_LabelContrastIsAtLeast4_5` (label brush vs button background, every kind); `Button_LongLabelAtNarrowWidth_DoesNotOverlapIcon` (width 160, 40-character label: icon bounds and text bounds do not intersect); `SecondaryButton_BorderIsStrongOutline` (border thickness 1.5, border brush is `Brush.BorderStrong`).
- [ ] **Step 2: Run** `--filter ButtonStyleTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `Spacing.axaml`, `ButtonIcon`, and the Button styles in `Styles.axaml`. Fixed `MinHeight`/`Height` per size, `Padding` horizontal 20 (regular) / 14 (compact), `FontSize` 15, `FontWeight` Medium, `CornerRadius` 12.
- [ ] **Step 4: Run** `--filter ButtonStyleTests` then the full suite. Expected: PASS (existing views still use `Button.primary`; unclassed buttons are restyled in Tasks 5 to 7).

Report changed files.

### Task 4: Documents, skill, mockups

**Files:**
- Create: `docs/design/DESIGN.md`, `.claude/skills/drivecheck-design/SKILL.md`
- Move: `docs/design/reference-bmw.DESIGN.md`, `reference-bmw-m.DESIGN.md`, `reference-tesla.DESIGN.md` into `docs/design/reference/` (same file names)
- Modify: `docs/design/README.md` (new paths, point to `DESIGN.md`), `CLAUDE.md` (two lines), `docs/design/drivecheck.fig` and `docs/design/screens/*.png` (via the open-pencil MCP)

**Interfaces:**
- Consumes: the final values from Tasks 1 to 3.

- [ ] **Step 1: Write `DESIGN.md`**, under 250 lines: principles (calm, plain words, one main action per screen, safe by default), tokens in words with a pointer to `tokens.json`, the button table, icon rules and list, spacing scale, states, wording rules from the research ("Stopped safely. Nothing was written.", cause / car state / next step in every error), what is deliberately different from ISTA, and what the reference files are for.
- [ ] **Step 2: Write `SKILL.md`** (name `drivecheck-design`; description says use for any UI, XAML, theme, mockup or design question in this project). Body under 80 lines: read order (`DESIGN.md`, `tokens.md`, the matching `screens/*.png`), allowed kit classes, forbidden things (hex in views, new button shapes, new fonts, BMW/Tesla look), after-UI-work checklist (run `contrast.py`, run ThemeTests, run the app and compare with the PNG), clean-room and branding rules.
- [ ] **Step 3: Move the three reference files**, then fix every link to them: `grep -rn "reference-" docs CLAUDE.md .claude` must show only `docs/design/reference/` paths.
- [ ] **Step 4: Add to `CLAUDE.md`**: "UI work: load the `drivecheck-design` skill first and follow `docs/design/DESIGN.md`." and "`replica-design` is for cloning other apps; do not use it for this app's own design."
- [ ] **Step 5: Update the mockups** with the open-pencil MCP (open `drivecheck.fig`): apply the new token colours, make every button one of the four kinds and two sizes, add the Connect "demo car" secondary button, a disabled-sidebar look, and the idle status wording. Run `lint`, then `export_image` for each changed screen into `docs/design/screens/` using the existing file names. Save the document.
- [ ] **Step 6: Verify**: `ls docs/design docs/design/reference`, the grep from Step 3, and open two exported PNGs to check them by eye.

Report changed files.

### Task 5: Shell (sidebar, logo, car card with menu)

**Files:**
- Modify: `src/Diag.App/Shell/MainWindow.axaml`, `src/Diag.App/Shell/NavigationItem.cs`, `src/Diag.App/Shell/ShellViewModel.cs`, `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Shell/MainWindowTests.cs`, `tests/Diag.App.Tests/Shell/ShellViewModelTests.cs`

**Interfaces:**
- Produces: `NavigationItem` gains `string IconKey` (Overview `LayoutDashboard`, Health check `Activity`, Problems `TriangleAlert`, Service `Wrench`, Settings `Settings`). `ShellViewModel.StatusText` when idle is the string `Shell.PressLook` ("Press Look for my car"). Add the `Unplug`, `Car` and `ChevronDown` Lucide icons to Task 2's set.
- The green box at the bottom of the sidebar is removed. A **car card** sits at the top of the sidebar, under the logo (user's choice): a button with a 32 px rounded icon square (`Car`; green soft fill when connected, amber soft when not), the car name (`HeaderTitle`-style text: "Demo car" or "Your car"; when idle "Not connected"), a second line with an 8 px dot (`Brush.Ok` / `Brush.Warn`) and `StatusTitle`/`StatusText`, and a `ChevronDown` icon. When `IsConnected` the card opens a flyout menu with "Connection details" (shows `StatusText`) and **Disconnect** (`Unplug` icon, bound to `DisconnectCommand`, uses `Brush.Stop` text). When idle the card is not a button (no chevron, no menu). The DEMO banner stays at the top of the main area; its text colour comes from the darker `warn` token.

Covers issues 1 (sidebar, logo), 2, 3 (Disconnect), 10, 11 and moves Disconnect as the user asked.

- [ ] **Step 1: Write failing tests**: `Sidebar_EveryItemShowsItsIcon` (five `Icon` controls with the five keys); `Logo_ShowsActivityIconNotAHeart`; `DisabledSidebarItem_TextContrastIsAtLeast4_5` (both themes); `Sidebar_HasNoGreenConnectionBox`; `CarCard_WhenIdle_ShowsNotConnectedPressLookAmberDotAndNoMenu`; `CarCard_WhenConnected_ShowsGreenDotAndChevron`; `CarCard_WhenConnected_MenuContainsDisconnectWithUnplugIcon` (open the flyout, find the item, invoke it, `DisconnectCommand` runs); `CarCard_LongNameAt1000Wide_TrimsAndKeepsChevronVisible`; `CarCard_HasStrongOutlineLikeSecondaryButton`.
- [ ] **Step 2: Run** `--filter "MainWindowTests|ShellViewModelTests"`. Expected: FAIL.
- [ ] **Step 3: Implement**: item template = `Icon` (18) + title with 12 gap; logo uses `Icon Activity` in the existing accent square; replace `Opacity 0.5` on `ListBoxItem:disabled` with foreground `Brush.MutedDisabled`; remove the old connection box and keep the "independent tool" note at the sidebar bottom; add the car card above the nav list with a `Flyout`/`MenuFlyout` bound as above; add the `Shell.PressLook` string and use it for the idle `StatusText`.
- [ ] **Step 4: Run** the filter, then the full suite. Expected: PASS.

Report changed files.

### Task 6: Connect screen

**Files:**
- Modify: `src/Diag.App/Features/Connect/ConnectView.axaml`, `src/Diag.App/Features/Connect/ConnectViewModel.cs`, `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Features/Connect/ConnectViewTests.cs`, `ConnectViewModelTests.cs`

**Interfaces:**
- Produces: `ConnectViewModel.ShowHints` is true only after a search found no car; new `ConnectViewModel.ShowConnectFailure` is true after a connect attempt failed and shows `ErrorText` plus a "Try again" secondary button, without the hints card.

Also: the demo-car button becomes a card (car icon in a rounded square, title "No car handy?", text "Try a practice car inside the app. Nothing real is read or changed.", and a full-width `secondary` button "Start the demo car" with the `Play` icon). New strings `Connect.Demo.Title`, `Connect.Demo.Body`, `Connect.Demo.Button`.

Covers issues 1 (step check, shield, lock), 3, 4, 12, and the Connect part of 9.

- [ ] **Step 1: Write failing tests**: VM: `Hints_AreHiddenWhenACarWasFoundButConnectFailed`, `Hints_AreShownWhenNoCarWasFound`. View: `DoneStep_ShowsCheckIcon` (when `CableDetected`, an `Icon` Key `Check` is in the step circle, no "✓" text); `NetworkCard_ShowsShieldIconAndReadOnlyCard_ShowsLockIcon`; `SearchButtons_UseKitClasses` (Search = `primary`, Cancel, Try again, demo car = `secondary`; none unclassed); `StepsAndCards_UseSpaceScale` (gap between help-column cards 24, between steps 12); `ConnectFailure_ShowsErrorAndTryAgainWithoutHintsCard`; `DemoCard_ShowsExplanationAndFullWidthSecondaryButton`; `ConnectView_AtMinWidth1000_LongErrorTextWraps` (error text of 200 characters stays inside the card bounds).
- [ ] **Step 2: Run** `--filter "ConnectViewTests|ConnectViewModelTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** in the view: icons as above (`Play`/`Search` on the search button via `ButtonIcon.Key`, `Plug` for connect), error and cable-status text use the new darker `Brush.Stop`/`Ok`/`Warn`, spacing from `Space.*`, and the new failure block. In the VM add `ShowConnectFailure` and narrow `ShowHints`; read the existing state fields first and keep the current state machine.
- [ ] **Step 4: Run** the filter and the full suite. Expected: PASS.

Report changed files.

### Task 7: Overview screen

**Files:**
- Modify: `src/Diag.App/Features/Overview/OverviewView.axaml`, `OverviewViewModel.cs`, `src/Diag.App/Resources/Strings.resx`
- Test: `tests/Diag.App.Tests/Features/Overview/*`

**Interfaces:**
- Produces: `OverviewViewModel.ProblemsDetailText` (string, empty when no result): "{n} should be checked soon · {m} for information" built from the last check; the Next service card keeps its single line when the second line cannot be read from the car.

Covers issues 5, 6, 7 and 8 (unchanged by design).

- [ ] **Step 1: Write failing tests**: `Cards_ShowIconsInRoundedSquares` (Problems `TriangleAlert`, Next service `Droplet`, Battery `BatteryCharging`; no "!", "⚙", "⚡" text); `RunHealthCheck_IsPrimaryWithPlayIcon`; `QuickActions_AreSecondaryRegularButtonsWithEraserRotateAndBatteryIcons`; `QuickActions_WhenDisabled_LabelContrastAtLeast4_5`; `ProblemsCard_ShowsSecondLineWhenLastCheckExists` and `ProblemsCard_HidesSecondLineWhenNoCheck` (VM); `Overview_AtMinWidth1000_ThreeCardsDoNotOverlap`.
- [ ] **Step 2: Run** `--filter Overview`. Expected: FAIL.
- [ ] **Step 3: Implement**: 40 x 40 rounded-square icon holders (radius 12, `AccentSoft`/`WarnSoft`/`OkSoft` fill, 20 px icon); hero button `primary` + `Play`; quick actions are `secondary` regular buttons with icons in a row (user's choice, no explanation text; a disabled one keeps its tooltip note); card gap 24; add `ProblemsDetailText` from the existing last-check data and its string format.
- [ ] **Step 4: Run** `--filter Overview` then the full suite. Expected: PASS.

Report changed files.

### Task 8: Check against the mockups and finish

**Files:**
- Modify: `docs/notes/app-run-notes.md` (look and feel note, one paragraph)

- [ ] **Step 1: Full tests**: `dotnet test` on the solution. Expected: all green.
- [ ] **Step 2: Contrast script**: `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json`. Expected: exit 0.
- [ ] **Step 3: Run the app** (`run` skill or `dotnet run --project src/Diag.App`), use the demo car, light and dark; compare Connect, Overview and the sidebar with `docs/design/screens/01-*`, `02-*`. List any difference against the 12 issues, one line each; fix small ones, report the rest.
- [ ] **Step 4: Leftover sweep**: `grep -rn "Opacity=\"0.5\"\|♥\|⚙\|⚡\|#[0-9A-Fa-f]\{6\}" src/Diag.App --include=*.axaml` shows no hex or glyph icons outside `Theme/`.
- [ ] **Step 5: List every changed file** for the user (no git).

---

## Self-review

- **Spec coverage:** 6.1 files (Task 4), 6.2 buttons (Task 3), 6.3 icons (Task 2), 6.4 colour (Task 1), 6.5 spacing (Task 3 and views), 6.6 skill and CLAUDE.md (Task 4), 6.7 issues 1 to 12 (Tasks 5 to 7; 9 in Task 1; 4 in Task 6; 8 stays by design). Mockup update (spec step 3) is Task 4 Step 5.
- **Names:** `Icon.Key`, `ButtonIcon.Key`, `Brush.AccentFill`, `Brush.MutedDisabled`, `Space.*`, `NavigationItem.IconKey`, `ShowConnectFailure`, `ProblemsDetailText` are used the same way in every task.
- **Proportion:** tasks give signatures, values and test names; bodies are left to the builder.
- **Open for the builder:** exact Avalonia template parts for hover and focus; whether the danger fill needs its own token (Task 3 says when).
