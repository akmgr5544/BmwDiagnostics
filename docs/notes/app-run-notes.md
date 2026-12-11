# Running the desktop app (plans 04-1 and 04-2)

## Run it

```
dotnet run --project src/Diag.App
```

macOS only for now (Windows is not tested or packaged until the app is finished on the Mac). The window is called DriveCheck, the
working name.

- **Try it without a car:** on the Connect screen press **No car handy? Try the demo car**. The demo car is the simulator running
  inside the app. Every screen then shows a DEMO banner and any battery or service value is labelled "demo value". The demo uses
  its own `demo` folder inside the data folder and never touches your real car data.
- **With a car:** plug in the ENET cable, switch the ignition on (engine off), press **Look for my car**, then **Connect**.
  Connecting only reads information. Nothing in this step of the build changes the car.
- **Local network permission (macOS):** when the app is started with `dotnet run`, the "find devices on your local network"
  permission belongs to the terminal that started it. If the car isn't found, check that your terminal app is allowed in
  System Settings, Privacy & Security, Local Network. If that stays unreliable, an unsigned `.app` build (plan 04-4) will be
  pulled forward.

## Where the data goes

The same folder as the CLI uses (on macOS usually `~/Library/Application Support/Diag`). To use another folder, set the
environment variable `DIAG_DATA_DIR` before starting. The app's own settings are in `app-settings.json` there (separate from the
CLI's `settings.json`). A missing or broken settings file never stops the app: the broken settings go back to their defaults.

## What works in this step, and what is still off

Works: Connect (demo or a real car), Overview, the sidebar with the connection box, light and dark theme (set in
`app-settings.json`: `"theme": "Light" | "Dark" | "System"`), the DEMO banner, Disconnect (closes the car file), and (plan 04-2) the
**Health check**: Run health check from the Overview or the sidebar, a progress bar with Cancel, the report (screen 03), the
Problem detail (screen 04) with Back, Save report (plain text file) and Copy for mechanic, and the last-check line on the Overview.
Problems in the sidebar opens the latest report once one exists. The check is read only and looks at every address.
Closing the window during a check asks first.

Still off, shown disabled with a note: **Clear fault codes** and **Clear this code** ("Arrives with the clear flow", plan 04-3),
**Reset service reminder**, and the sidebar items Live data, Service and Settings (later plans). Problems stays disabled with
"Run a health check first" until a report exists. **Register new battery** is "Coming later". Not available yet (the engine can't
read them): times seen, first seen and last seen on the Problem detail show "Not available yet"; car year, model and kilometres
are not shown. On a real car the Overview shows "Not available for this car yet." for battery and next service, because no
verified way to read them exists yet.

## First real-car session with the app (checklist)

1. Start the app, press Look for my car. Expect: the found card with `VIN WBA…last4 · gateway <ip>` (never the full VIN).
2. Connect. Expect: the Overview with no DEMO banner, "No check yet", and "Not available for this car yet." on the battery and
   next-service cards.
3. Disconnect, then close the window. Expect: no error, the car's file in `cars/` can be opened again by the CLI
   (`diag snapshots list`).
4. If no car is found: try the three hints on screen, and the local network permission note above.
5. Health check (read only): press Run health check. Expect about 40 to 50 seconds with every address checked ("Checking unit N of
   M"), Cancel stopping it at once with "The check was stopped" and no report, and nothing written to the car. After it finishes:
   the report, a fault row opens the Problem detail, Back returns, Save report writes a text file with the masked VIN only.

## Known limits of this step

- The adapter name on the Connect screen is the system name (like `en8`), not the name from System Settings.
- Closing the window asks first only when an operation is running (today: a health check).

## Look and feel (design system, plan 05)

The look is one kit in `src/Diag.App/Theme`: button styles in `Styles.axaml` (classes `primary`, `secondary`, `quiet`, `danger`, `card`, with `ButtonIcon.Key` for the icon), the icon set in `Icons.axaml` (Lucide-based path geometries, used by key) and the spacing scale in `Spacing.axaml`. The rules (tokens, button hierarchy, contrast, spacing) are in `docs/design/DESIGN.md` and in the `drivecheck-design` skill; read them before adding a screen. To check a change, run `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json` (exit 0 means every colour pair passes) and the `ThemeTests`, `ButtonStyleTests` and `IconTests` in `tests/Diag.App.Tests/Theme`. Screens 09 to 13 in `docs/design/screens` are designed but not built yet.
