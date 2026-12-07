# OpenCool 0.9.2

An open-source, local-only Windows tool that reproduces and improves on the tray UX of Outbyte Camomile — no PRO, subscriptions, licensing servers, telemetry or network access.

## Repository layout

- `OpenCool/` — the WinForms tray application.
- `OpenCool.Tests/` — power-plan rollback and sensor-selection checks.
- `OpenCool.UiCheck/` — live UI harness (page screenshots, cooling toggle).
- `OpenCool.Installer/` — self-contained setup executable.
- `camomile-analysis/` — reverse-engineering notes and scripts used to reproduce Camomile's behaviour.

## Single-window tray UI

The tray popup is the only main window. Clicking `Autopilot`, `Overlay`, `Settings`, `System` or `Privacy` switches pages **inside the same window** — no secondary windows open. (The optional overlay is a separate always-on-top strip.)

- **Left-click** the tray icon to open the popup; **right-click** for the context menu.
- The popup has a compact layered-glass header, prominent live CPU temperature, smoothed teal graph with axis labels, Cooling Mode switch, icon-led hardware rows, and a six-button navigation bar with locally drawn icons.
- Every page is designed for the compact 704×648 popup: Home, Autopilot, Overlay, Settings, System, Privacy.
- Refined glassmorphism uses subtle navy/teal gradients, soft card shadows, restrained glow, consistent radii and borders. A clear close (`✕`) button sits in the top-right corner, and the OpenCool icon appears in the taskbar while the popup is visible.

`OpenCool.UiCheck` captures live page screenshots into `camomile-analysis/pages/`.

## Why the readings are accurate

- CPU temperature candidates are scored by sensor name: package / Tctl / Tdie / socket first, then CCD / core, then generic CPU; ambient/board sensors are penalised. A 5-sample median suppresses spikes.
- Every candidate is cross-checked against other device sensors: a reading more than 12 °C below the GPU/SSD median is discarded (this is what caused the old misleading `16.9°C` from ACPI firmware). WMI/ACPI is only a last resort and is labelled `ACPI firmware (low confidence)` in System → Source.
- On AMD systems the real die temperature is read from the SMU through the bundled open-source **RyzenAdj** tool (`THM VALUE CORE`). Verified live on this Ryzen 5 5500: `54–57°C`, not the stale `16.9°C` ACPI value. While anti-cheat software is running the SMU reader is suspended and the fallback chain above supplies the value.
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
- A shareable installer is provided: `OpenCool.Installer/publish/OpenCoolSetup.exe`.
  - It is a **self-contained single-file** executable, so it runs on a PC without .NET installed.
  - It embeds a **self-contained single-file** OpenCool executable (no .NET runtime needed on the friend's PC).
  - Installs to `%LOCALAPPDATA%\Programs\OpenCool`, creates Desktop/Start Menu shortcuts and an Uninstall registry entry.
  - Supports silent install/uninstall: `OpenCoolSetup.exe --install` / `--uninstall`.
  - The GUI has Install / Uninstall / Close buttons.

Verified live:

```
installed MB: 115.4
desktop shortcut: True
start menu shortcut: True
registry uninstall entry: True
```

To refresh the embedded app after code changes (run from the repository root):

```powershell
dotnet publish OpenCool/OpenCool.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o OpenCool/publish
dotnet publish OpenCool.Installer/OpenCool.Installer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o OpenCool.Installer/publish
```

## Build and run

```powershell
dotnet build OpenCool/OpenCool.csproj -c Release
```

Run `OpenCool\bin\Release\net10.0-windows\OpenCool.exe` (UAC prompt appears because power-plan writes need elevation).

## Tests

```powershell
dotnet run --project OpenCool.Tests/OpenCool.Tests.csproj -c Release
dotnet run --project OpenCool.UiCheck/OpenCool.UiCheck.csproj -c Release
```

`OpenCool.Tests` verifies power-plan rollback and live-temperature sensor selection. `OpenCool.UiCheck` launches the real popup, switches all six pages, captures screenshots, toggles cooling live, and clicks the real close button.

## Privacy and security

- No network requests, telemetry, analytics, accounts or license servers.
- No kernel driver is installed persistently; the bundled RyzenAdj binary loads WinRing0x64.sys at runtime to reach the SMU. Anti-cheat software blocks that, so the SMU reader is suspended while a known anti-cheat is running.
- Local storage only: `%LOCALAPPDATA%\OpenCool\settings.json`.
- Admin rights are requested only to change power plans.

## Anti-cheat compatibility

OpenCool's RyzenAdj temperature reader conflicts with Easy Anti-Cheat: a protected game is closed mid-match with `Game Security Violation Detected (0x0000000D) [ryzenadj.exe]`. The SMU reader is now suspended while anti-cheat is detected (`AntiCheatGuard`), and the normal sensor fallback supplies the CPU temperature instead. Do not rename or disguise `ryzenadj.exe` to avoid detection.

## Licenses

OpenCool: MIT. LibreHardwareMonitorLib: MPL-2.0. Independent implementation from observed behaviour; no Camomile code or assets included.
