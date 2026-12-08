using System.Diagnostics;

namespace OpenCool;

/// <summary>
/// Anti-cheat software treats RyzenAdj (and the WinRing0 driver it loads) as a
/// blocked tool and terminates protected games when it appears. While one of
/// these is running the AMD SMU reader must stay idle; the normal sensor
/// fallback chain then supplies the CPU temperature.
/// </summary>
internal static class AntiCheatGuard
{
    // Process names (without ".exe") of anti-cheat clients and their services:
    // Easy Anti-Cheat, BattlEye, Riot Vanguard (vgc.exe while vgk.sys runs),
    // FACEIT, nProtect GameGuard, XIGNCODE, mhyprot and Tencent ACE.
    private static readonly string[] BlockedProcessNames =
    {
        "EasyAntiCheat",
        "EasyAntiCheat_EOS",
        "BEService",
        "BEService_x64",
        "BattlEye",
        "vgc",
        "vgtray",
        "faceit",
        "faceitclient",
        "GameMon",
        "GameMon64",
        "XignCode",
        "xhunter1",
        "mhyprot2",
        "SGuard64",
        "SGuardSvc64",
    };

    public static bool IsBlockedProcessName(string processName) =>
        BlockedProcessNames.Contains(processName, StringComparer.OrdinalIgnoreCase) ||
        processName.Contains("anticheat", StringComparison.OrdinalIgnoreCase) ||
        processName.Contains("anti-cheat", StringComparison.OrdinalIgnoreCase) ||
        processName.Contains("easyanticheat", StringComparison.OrdinalIgnoreCase) ||
        processName.Contains("battleye", StringComparison.OrdinalIgnoreCase);

    /// <summary>True while any known anti-cheat process is running.</summary>
    public static bool IsRunning()
    {
        try
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    if (IsBlockedProcessName(process.ProcessName))
                        return true;
                }
            }
        }
        catch
        {
            // Process enumeration is best-effort: if it fails, keep the
            // accurate reader rather than disabling it permanently.
        }
        return false;
    }
}
