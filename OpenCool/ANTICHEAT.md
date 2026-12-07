# Anti-cheat compatibility: known conflict with Easy Anti-Cheat

Status: **fixed 7 December 2026 (option 1).** Read this before changing anything in
`MonitoringService.ReadRyzenAdjTemperature()`.

## Symptom

Rocket League (Easy Anti-Cheat protected) closes mid-match with no crash dialog, no minidump
and no Windows application-error entry. It happens at random points in a match, repeatedly
through an evening. Any other game protected by Easy Anti-Cheat or BattlEye is expected to
behave the same way.

## Root cause

`MonitoringService.ReadRyzenAdjTemperature()` (MonitoringService.cs:271) starts
`RyzenAdj\ryzenadj.exe -i` as a child process to read the AMD SMU die temperature. It is
called from the sensor refresh path (MonitoringService.cs:85) on every tick, for AMD CPUs.

- Refresh interval defaults to **2000 ms** (`Settings.RefreshIntervalMs`, Settings.cs:31),
  floor 500 ms (MonitoringService.cs:59).
- So while OpenCool runs on an AMD machine, a new `ryzenadj.exe` is spawned **every two
  seconds, continuously** - not only when a cooling profile is applied.

Easy Anti-Cheat treats `ryzenadj.exe` as a blocked tool. Once its protected session is
active, it detects the process and terminates the game:

```
Application pop-up: Easy Anti-Cheat : Game Security Violation Detected (0x0000000D) [ryzenadj.exe]
```

Because the spawn repeats every 2 s, the kill lands at an arbitrary point in the match, which
is why it presents as a random crash rather than a startup failure.

## Evidence (this machine: Ryzen 5 5500, Windows, OpenCool 0.9.2)

Windows **System** log, provider `Application Popup`, event ID 26. Ten occurrences in three
days, none from anything else:

| Timestamp (IST) | Message |
|---|---|
| 2026-11-28 23:15:07 | Game Security Violation Detected (0x0000000D) [ryzenadj.exe] |
| 2026-11-29 01:37:35 | same |
| 2026-11-29 02:01:13 | same |
| 2026-11-29 23:10:24 | same |
| 2026-11-29 23:26:54 | same |
| 2026-11-29 23:29:42 | same |
| 2026-11-30 19:27:24 | same |
| 2026-11-30 19:29:04 | same |
| 2026-11-30 20:20:50 | same |
| 2026-11-30 20:24:00 | same |

Query used:

```powershell
Get-WinEvent -FilterHashtable @{LogName='System'; StartTime=(Get-Date).AddDays(-3)} |
  Where-Object { $_.Message -like '*Anti-Cheat*' } |
  Select-Object TimeCreated, Id, ProviderName, Message
```

Correlation with the game: 9 of the last 12 Rocket League session logs stop mid-line with no
exit sequence; the three sessions quit by the player all end with `appRequestExit(0)`. Each
abrupt stop follows an EAC protected-session start by under a minute. Session ends
19:21:19, 19:28:34, 20:20:33 and 20:22:49 sit against violations at 19:27:24, 19:29:04,
20:20:50 and 20:24:00.

Confirmed by removing the cause: with OpenCool exited at 20:27 on 30 Nov, the running session
continued past the point where it had been failing and no further violations were logged.

## Scope

Any game running Easy Anti-Cheat, BattlEye or another anti-cheat that blocks RyzenAdj or
WinRing0 can be terminated the same way.

Maintainer note: `README.md` says "No kernel driver installation". That is inaccurate as
written - `RyzenAdj\` bundles `WinRing0x64.sys` and `inpoutx64.dll`, which `ryzenadj.exe`
loads to reach the SMU. WinRing0 is on Microsoft's vulnerable driver blocklist and is blocked
by several anti-cheat systems independently of ryzenadj.exe. (README corrected 7 December 2026;
the SMU reader is now suspended while anti-cheat runs.) Correct that sentence as part of
the fix.

## Fix applied (7 December 2026)

Option 1 (guard) is implemented: `AntiCheatGuard.IsRunning()` checks for known anti-cheat
processes before every RyzenAdj spawn, and `ReadRyzenAdjTemperature()` returns null while any
is present. The existing fallback chain (`SelectCpuTemperature`, then WMI/ACPI) supplies the
value instead. The process list lives in `OpenCool/AntiCheatGuard.cs` and is covered by
`OpenCool.Tests`.

Option 2 (read Tctl/Tdie from LibreHardwareMonitor) was checked first and is not viable on
this machine: the elevated diagnostics log shows `Temperature | Core (Tctl/Tdie) = 0` from
LibreHardwareMonitor, so dropping RyzenAdj would leave only the stale ACPI reading (16.9 °C).
Revisit it if a newer LibreHardwareMonitor exposes a real Tctl/Tdie value.

In-game verification (below) is still pending.

## Fix options, in order of preference

1. **Skip the external binary while a protected game runs.** Detect known anti-cheat
   processes or services (`EasyAntiCheat.exe`, `EasyAntiCheat_EOS.exe`, `BEService.exe`,
   `vgc.exe`, `vgk.sys`) and return null from `ReadRyzenAdjTemperature()` while any is
   present. The fallback path already handles null: `SelectCpuTemperature(snapshot)`, then
   WMI. Cheapest fix; detection lists go stale.
2. **Drop the external process entirely (preferred long term).** LibreHardwareMonitor already
   exposes AMD Tctl/Tdie sensors through the same `Computer` object used for every other
   sensor. Read the die temperature from there and delete the `ryzenadj.exe` spawn - which
   also removes the bundled driver files from the install. Verify the reading matches
   `ryzenadj -i` within a few degrees before removing the fallback.
3. **Make it opt-in.** Default the SMU reader off, behind a Settings toggle labelled plainly
   that it forces protected games to close.

A longer refresh interval is **not** a fix: EAC kills the game on the first spawn it sees,
whether that is two seconds or two minutes into the session.

## Do not

Do not rename, repack, obfuscate or otherwise disguise `ryzenadj.exe`, and do not try to hide
the process from anti-cheat. That is evasion: it gets players banned, it breaches the EAC
terms, and it is not an acceptable fix for this project.

## Verifying a fix

1. Start OpenCool and watch `Get-Process ryzenadj -ErrorAction SilentlyContinue` for 30 s:
   it must stay empty.
2. Launch an EAC-protected game and play past 10 minutes.
3. Confirm no new event ID 26 mentioning `[ryzenadj.exe]` in the System log, and that the
   session log ends with `appRequestExit(0)` on a normal quit.

---

Diagnosed on Basit's machine by ImpressiveBot, 30 November 2026, from the Windows event log,
Rocket League session logs and the OpenCool source.