# Running the desktop app (plan 04-1)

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
`app-settings.json`: `"theme": "Light" | "Dark" | "System"`), the DEMO banner, Disconnect (closes the car file).

Still off, shown disabled with a note: **Run health check**, **Clear fault codes**, **Reset service reminder** and the sidebar
items Health check, Problems, Service and Settings. They arrive in plans 04-2 to 04-4 (not written yet). **Register new battery**
is "Coming later". On a real car the Overview shows "Not available for this car yet." for battery and next service, because no
verified way to read them exists yet.

## First real-car session with the app (checklist)

1. Start the app, press Look for my car. Expect: the found card with `VIN WBA…last4 · gateway <ip>` (never the full VIN).
2. Connect. Expect: the Overview with no DEMO banner, "No check yet", and "Not available for this car yet." on the battery and
   next-service cards.
3. Disconnect, then close the window. Expect: no error, the car's file in `cars/` can be opened again by the CLI
   (`diag snapshots list`).
4. If no car is found: try the three hints on screen, and the local network permission note above.

## Known limits of this step

- The adapter name on the Connect screen is the system name (like `en8`), not the name from System Settings.
- Closing the window asks first only when an operation is running; no operation exists yet in this step, so it never asks today.

## Look and feel (design system, plan 05)

The look is one kit in `src/Diag.App/Theme`: button styles in `Styles.axaml` (classes `primary`, `secondary`, `quiet`, `danger`, `card`, with `ButtonIcon.Key` for the icon), the icon set in `Icons.axaml` (Lucide-based path geometries, used by key) and the spacing scale in `Spacing.axaml`. The rules (tokens, button hierarchy, contrast, spacing) are in `docs/design/DESIGN.md` and in the `drivecheck-design` skill; read them before adding a screen. To check a change, run `python3 .claude/skills/drivecheck-design/contrast.py docs/design/tokens.json` (exit 0 means every colour pair passes) and the `ThemeTests`, `ButtonStyleTests` and `IconTests` in `tests/Diag.App.Tests/Theme`. Screens 09 to 13 in `docs/design/screens` are designed but not built yet.
