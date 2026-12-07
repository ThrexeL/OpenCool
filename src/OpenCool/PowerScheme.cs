using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenCool;

/// <summary>
/// Thin wrapper over PowrProf.dll. Reproduces the cooling behaviour observed in
/// Outbyte Camomile 2.6: a duplicated power plan with turbo disabled and the
/// maximum processor state capped at 99%.
/// </summary>
internal static class PowerScheme
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    public static readonly Guid MinProcessorState = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    public static readonly Guid MaxProcessorState = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    public static readonly Guid PerformanceBoostMode = new("be337238-0d82-4146-a960-4f3749d470c7");

    private const uint AccessScheme = 16; // POWER_DATA_ACCESSOR: ACCESS_SCHEME
    public const string CoolingSchemeName = "OpenCool Cooling";

    /// <summary>True when the current process has administrator rights.</summary>
    public static bool IsElevated
    {
        get
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }

    [DllImport("PowrProf.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr rootPowerKey, out IntPtr activeGuid);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr rootPowerKey, ref Guid schemeGuid);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerDuplicateScheme(
        IntPtr rootPowerKey, ref Guid sourceGuid, out IntPtr duplicatedGuid);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerEnumerate(
        IntPtr rootPowerKey, IntPtr schemeGuid, IntPtr subGroupGuid,
        uint accessFlags, uint index, out Guid buffer, ref uint bufferSize);

    [DllImport("PowrProf.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey, ref Guid schemeGuid, IntPtr subGroupGuid, IntPtr settingGuid,
        StringBuilder buffer, ref uint bufferSize);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid,
        ref Guid settingGuid, uint valueIndex);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerWriteDCValueIndex(
        IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid,
        ref Guid settingGuid, uint valueIndex);

    [DllImport("PowrProf.dll")]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid,
        ref Guid settingGuid, out uint valueIndex);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static void Check(uint error, string operation)
    {
        if (error != 0)
            throw new InvalidOperationException($"{operation} failed with Win32 error 0x{error:X8}.");
    }

    public static Guid GetActiveScheme()
    {
        Check(PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr), "PowerGetActiveScheme");
        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    public static void SetActiveScheme(Guid scheme)
    {
        Check(PowerSetActiveScheme(IntPtr.Zero, ref scheme), "PowerSetActiveScheme");
    }

    public static IEnumerable<Guid> EnumerateSchemes()
    {
        uint index = 0;
        while (true)
        {
            uint size = 16;
            uint error = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                AccessScheme, index, out Guid guid, ref size);
            if (error == 0x00000103 /* ERROR_NO_MORE_ITEMS */)
                yield break;
            Check(error, "PowerEnumerate");
            yield return guid;
            index++;
        }
    }

    public static bool SchemeExists(Guid scheme) => EnumerateSchemes().Contains(scheme);

    public static string GetFriendlyName(Guid scheme)
    {
        var buffer = new StringBuilder(256);
        uint size = 512;
        uint error = PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero,
            buffer, ref size);
        return error == 0 ? buffer.ToString() : string.Empty;
    }

    public static Guid? FindSchemeByName(string name)
    {
        foreach (Guid scheme in EnumerateSchemes())
        {
            if (string.Equals(GetFriendlyName(scheme), name, StringComparison.OrdinalIgnoreCase))
                return scheme;
        }
        return null;
    }

    /// <summary>Creates a new cooling plan by duplicating the Balanced plan.</summary>
    public static Guid CreateCoolingScheme()
    {
        Guid source = Balanced;
        Check(PowerDuplicateScheme(IntPtr.Zero, ref source, out IntPtr ptr), "PowerDuplicateScheme");
        Guid scheme;
        try
        {
            scheme = Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            LocalFree(ptr);
        }

        SetFriendlyName(scheme, CoolingSchemeName);
        Configure(scheme);
        return scheme;
    }

    /// <summary>
    /// Applies the observed cooling values: 5% minimum, 99% maximum, boost disabled.
    /// These are exactly the values Camomile writes into its own power plan.
    /// </summary>
    public static void Configure(Guid scheme)
    {
        Write(scheme, MinProcessorState, 5);
        Write(scheme, MaxProcessorState, 99);
        Write(scheme, PerformanceBoostMode, 0); // 0 = Disabled
    }

    private static void Write(Guid scheme, Guid setting, uint value)
    {
        Guid subgroup = SubProcessor;
        Check(PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value),
            $"PowerWriteACValueIndex({setting})");
        Check(PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value),
            $"PowerWriteDCValueIndex({setting})");
    }

    /// <summary>
    /// Uses powercfg instead of PowerWriteFriendlyName. The P/Invoke form of that
    /// API crashes the CLR on some Windows builds when null subgroup/setting
    /// pointers are required for a scheme-level name.
    /// </summary>
    private static void SetFriendlyName(Guid scheme, string name)
    {
        var start = new ProcessStartInfo("powercfg.exe",
            $"/changename {scheme} \"{name}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using Process? process = Process.Start(start);
        if (process is null)
            throw new InvalidOperationException("Could not start powercfg.exe.");
        process.WaitForExit(10000);
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"powercfg /changename failed with exit code {process.ExitCode}: " +
                process.StandardError.ReadToEnd());
    }

    public static void DeleteScheme(Guid scheme)
    {
        var start = new ProcessStartInfo("powercfg.exe", $"/delete {scheme}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using Process? process = Process.Start(start);
        process?.WaitForExit(10000);
    }

    /// <summary>
    /// Removes duplicate "Balanced" plans left behind by the earlier crashed
    /// attempts. The real Balanced plan and the active plan are never touched.
    /// </summary>
    public static void CleanupOrphanedDuplicateSchemes()
    {
        Guid active = GetActiveScheme();
        foreach (Guid scheme in EnumerateSchemes().ToList())
        {
            if (scheme == Balanced || scheme == active)
                continue;
            if (string.Equals(GetFriendlyName(scheme), "Balanced", StringComparison.Ordinal))
                DeleteScheme(scheme);
        }
    }

    /// <summary>A plan is a cooling plan if it comes from Camomile/OpenCool or
    /// carries the cooling values (99% cap, boost disabled).</summary>
    public static bool IsCoolingScheme(Guid scheme)
    {
        string name = GetFriendlyName(scheme);
        if (name.Contains("camomile", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("opencool", StringComparison.OrdinalIgnoreCase))
            return true;
        string details = Describe(scheme);
        return details.Contains("max=99%", StringComparison.Ordinal) &&
               details.Contains("boost=0", StringComparison.Ordinal);
    }

    public static string Describe(Guid scheme)
    {
        static uint Read(Guid s, Guid setting)
        {
            Guid subgroup = SubProcessor;
            uint error = PowerReadACValueIndex(IntPtr.Zero, ref s, ref subgroup, ref setting, out uint v);
            return error == 0 ? v : uint.MaxValue;
        }

        uint boost = Read(scheme, PerformanceBoostMode);
        return $"min={Read(scheme, MinProcessorState)}%, " +
               $"max={Read(scheme, MaxProcessorState)}%, " +
               $"boost={(boost == uint.MaxValue ? "n/a" : boost.ToString())}";
    }
}
