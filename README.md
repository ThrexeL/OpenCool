# OpenCool

An open-source, local-only Windows tool that reproduces and improves on the tray UX of Outbyte Camomile — no PRO, subscriptions, licensing servers, telemetry or network access.

## Repository layout

- `src/OpenCool/` — the WinForms tray application.
- `src/OpenCool.Installer/` — setup executable (embeds the published app).
- `tests/OpenCool.Tests/` — power-plan rollback, sensor selection and CPU temperature checks.
- `tests/OpenCool.UiCheck/` — live UI harness (page screenshots, cooling toggle).
- `camomile-analysis/` — reverse-engineering notes and scripts used to reproduce Camomile's behaviour.
- `OpenCool.slnx` — solution for all four projects; `Directory.Build.props` holds shared settings.

## Single-window tray UI

The tray popup is the only main window. Clicking `Autopilot`, `Overlay`, `Settings`, `System` or `Privacy` switches pages **inside the same window** — no secondary windows open. (The optional overlay is a separate always-on-top strip.)

- **Left-click** the tray icon to open the popup; **right-click** for the context menu.
- The popup opens at launch unless **Settings → Start minimized to tray** is enabled.
- The header has settings, minimize-to-tray and close buttons. **Settings → Pin popup above other windows** controls whether the popup stays on top.
- The popup fades and slides in, and the Cooling Mode switch animates, for a smoother, more modern feel.
- The popup has a compact layered-glass header, prominent live CPU temperature, smoothed teal graph with axis labels, Cooling Mode switch, icon-led hardware rows, and a six-button navigation bar with locally drawn icons.
- Every page is designed for the compact 704×648 popup: Home, Autopilot, Overlay, Settings, System, Privacy.
- Refined glassmorphism uses subtle navy/teal gradients, soft card shadows, restrained glow, consistent radii and borders. A clear close (`✕`) button sits in the top-right corner, and the OpenCool icon appears in the taskbar while the popup is visible.

`OpenCool.UiCheck` captures live page screenshots into `camomile-analysis/pages/`.

## Why the readings are accurate

- CPU temperature selection lives in `CpuTemperature` and is covered by the test suite. Sensors are ranked by name, with die-level sensors first: `Tdie` → `CPU Package` → `Tctl` → `PECI` → `CCD`, then `Core Max` / `Core Average` / individual cores, then generic CPU and finally board/socket sensors.
- Firmware thresholds (`TjMax`, `Critical Temperature`, `Temperature Limit`, …) are never treated as readings, and values outside 0–120 °C are ignored. When several cores are exposed, the hottest one is used.
- The "far below other devices" cross-check only applies to low-confidence sensors (generic/board), so a genuinely idle CPU is never discarded; Intel Package/PECI, AMD Tdie/Tctl and core readings are always kept. WMI/ACPI is a last resort labelled `ACPI firmware (low confidence)` in System → Source.
- On AMD systems the die temperature comes from the SMU through the bundled open-source **RyzenAdj** tool (`THM VALUE CORE`) only when LibreHardwareMonitor has no die-level reading, so the external process is spawned as rarely as possible. Verified live on this Ryzen 5 5500: `54–57°C`, not the stale `16.9°C` ACPI value. While anti-cheat software is running the SMU reader is suspended and the fallback chain above supplies the value.
- A 5-sample median suppresses spikes.
- RyzenAdj is bundled locally in `RyzenAdj/` (LGPL-3.0; license text included). No network access.
- If RyzenAdj is unavailable, LibreHardwareMonitor CPU sensors are used, and ACPI firmware is a last resort labelled `ACPI firmware (low confidence)` under System → Source.
- Friendly device names are used in the Hardware card (WD Blue SN5000, HS-SSD-C100 240G, Radeon RX 6600).
- SSD/GPU firmware thresholds such as `Critical Temperature` and `Warning Temperature` are excluded from live readings; the preferred live sensor is selected per device.
- CPU speed uses the Windows live processor-performance counter when hardware clock sensors are unavailable, and the maximum includes the highest observed boost (displayed at 50 MHz precision) instead of repeating the 3600 MHz base clock.
- Sensor rows are created once and only their text changes on refresh; unused rows are hidden and the rest compacted, so there is no flicker or blank `—` rows.

## Cooling rollback

Cooling creates a power plan named `OpenCool Cooling` (turbo disabled, 99% cap) and restores your chosen original plan when switched off. The original plan is auto-detected (first non-cooling plan, preferring a user-named one) and can be changed in **Settings → Original power plan**.

Live test result:

```
before=Dynamic Boost Performance
on=OpenCool Cooling (button ON)
off=Dynamic Boost Performance (button OFF)
restored=True
```

## Desktop shortcut and installer

- A Desktop shortcut and a Start Menu shortcut were created for the development build.
- A shareable installer is provided: `src/OpenCool.Installer/publish/OpenCoolSetup.exe`.
  - It is a **self-contained single-file** executable (compressed), so it runs on a PC without .NET installed.
  - It embeds a **self-contained single-file** OpenCool executable.
  - Installs to `%LOCALAPPDATA%\Programs\OpenCool`, creates Start Menu (and optional Desktop) shortcuts and an Uninstall registry entry.
  - Supports silent install/uninstall: `OpenCoolSetup.exe --install` / `--uninstall` (exit code 0 on success, 1 on failure; failures are logged to `%TEMP%\OpenCoolSetup.log`).
  - Uninstalling goes through `OpenCool.exe --uninstall`: it restores the original power plan, removes the cooling plan, shortcuts, startup entry, registry entry and saved settings, then deletes the install folder.

Verified live:

```
installed MB: 115.7
desktop shortcut: True
start menu shortcut: True
registry uninstall entry: True
```

To refresh the embedded app after code changes (run from the repository root), either run `build.ps1` or:

```powershell
dotnet publish src/OpenCool/OpenCool.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o src/OpenCool/publish
dotnet publish src/OpenCool.Installer/OpenCool.Installer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o src/OpenCool.Installer/publish
```

## Build and run

```powershell
dotnet build OpenCool.slnx -c Release
```

Run `src\OpenCool\bin\Release\net10.0-windows\OpenCool.exe` (UAC prompt appears because power-plan writes need elevation).

## Tests

```powershell
# Power-plan rollback, sensor selection, anti-cheat guard and CPU temperature cases
dotnet run --project tests/OpenCool.Tests/OpenCool.Tests.csproj -c Release
# Same checks without touching power plans (no elevation needed)
dotnet run --project tests/OpenCool.Tests/OpenCool.Tests.csproj -c Release -- --sensors-only
# Live UI: launches the popup, switches pages, captures screenshots, toggles cooling
dotnet run --project tests/OpenCool.UiCheck/OpenCool.UiCheck.csproj -c Release
```

`OpenCool.Tests` verifies power-plan rollback and the pure sensor logic. `OpenCool.UiCheck` launches the real popup, switches all six pages, captures screenshots, toggles cooling live, and clicks the real close button.

## Privacy and security

- No network requests, telemetry, analytics, accounts or license servers.
- No kernel driver is installed persistently; the bundled RyzenAdj binary loads WinRing0x64.sys at runtime to reach the SMU. Anti-cheat software blocks that, so the SMU reader is suspended while a known anti-cheat is running.
- Local storage only: `%LOCALAPPDATA%\OpenCool\settings.json`.
- Administrator rights are used for hardware sensor access and power-plan changes: the app elevates itself at launch, while uninstall runs unelevated. "Start with Windows" creates an elevated logon scheduled task instead of a Run entry, so logging in never shows a UAC prompt.

## Anti-cheat compatibility

OpenCool's RyzenAdj temperature reader conflicts with Easy Anti-Cheat: a protected game is closed mid-match with `Game Security Violation Detected (0x0000000D) [ryzenadj.exe]`. Temperatures are now read through the bundled libryzenadj library in-process (read-only; no `ryzenadj.exe` process is spawned), keeping readings live during games. The legacy spawn path remains as a fallback and is suspended while anti-cheat is detected (`AntiCheatGuard`), showing the last reading labelled "paused by anti-cheat" in that case. Do not rename or disguise `ryzenadj.exe` to avoid detection.

## Licenses

OpenCool: MIT. LibreHardwareMonitorLib: MPL-2.0. RyzenAdj: LGPL-3.0. WinRing0: GPL-3.0; its copyright/source notice and full license are in `src/OpenCool/licenses/WinRing0-NOTICE.txt` and `WinRing0-GPL-3.0.txt`. Independent implementation from observed behaviour; no Camomile code or assets included.
