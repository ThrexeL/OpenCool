using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;
using Microsoft.VisualBasic.Devices;

namespace OpenCool;

internal sealed class SensorSnapshot
{
    public float? CpuTemp { get; set; }
    public float? CpuLoad { get; set; }
    public float? CpuPower { get; set; }
    public float? CpuClock { get; set; }
    public float? CpuMaxClock { get; set; }
    public float? GpuTemp { get; set; }
    public float? GpuLoad { get; set; }
    public float? GpuPower { get; set; }
    public float? FanRpm { get; set; }
    public double MemoryUsedGb { get; set; }
    public double MemoryTotalGb { get; set; }
    public string CpuName { get; set; } = "Unknown CPU";
    public string GpuName { get; set; } = "Unknown GPU";
    public string OsName { get; set; } = Environment.OSVersion.ToString();
    public List<(string Name, float Value)> Temperatures { get; set; } = new();
    public List<(string Name, float Value)> CpuTemperatureCandidates { get; set; } = new();
    public List<(string Name, float Value)> DeviceTemperatures { get; set; } = new();
    public string CpuTemperatureSource { get; set; } = "unavailable";
    public DateTime Time { get; set; } = DateTime.Now;
}

/// <summary>Local-only hardware monitoring via LibreHardwareMonitorLib (MPL-2.0).</summary>
internal sealed class MonitoringService : IDisposable
{
    private readonly AppSettings settings;
    private readonly LibreHardwareMonitor.Hardware.Computer computer;
    private readonly System.Windows.Forms.Timer timer;
    private readonly Queue<float> cpuHistory = new();
    private readonly object smuLock = new();
    private float? smuTemperature;
    private bool smuFromSpawn;
    private long smuTimestamp;
    private bool smuReading;
    private bool smuAttempted;
    private int smuFailures;
    private float peakCpuClock;
    private DateTime lastAlert = DateTime.MinValue;
    private DateTime lastDiagnostic = DateTime.MinValue;

    public event EventHandler<SensorSnapshot>? Updated;
    public event EventHandler<float>? HighTemperature;

    public MonitoringService(AppSettings settings)
    {
        this.settings = settings;
        computer = new LibreHardwareMonitor.Hardware.Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
            IsBatteryEnabled = true,
        };
        timer = new System.Windows.Forms.Timer { Interval = Math.Max(500, settings.RefreshIntervalMs) };
        timer.Tick += (_, _) => Refresh();
    }

    public void Start()
    {
        try { computer.Open(); }
        catch { /* Hardware access may be limited; other sensors still work. */ }
        timer.Interval = Math.Max(500, settings.RefreshIntervalMs);
        timer.Start();
        Refresh();
    }

    public void SetInterval(int milliseconds) => timer.Interval = Math.Max(500, milliseconds);

    public void Refresh()
    {
        var snapshot = new SensorSnapshot();
        try
        {
            foreach (IHardware hardware in computer.Hardware)
                Walk(hardware, snapshot);

            CpuTemperature.Reading cpu = CpuTemperature.Select(
                snapshot.CpuTemperatureCandidates, snapshot.Temperatures);
            float? reading = cpu.Value;
            string source = cpu.Source;

            // Prefer the AMD SMU die temperature only when LibreHardwareMonitor
            // has no die-level reading, so ryzenadj.exe is spawned as rarely as
            // possible (it conflicts with anti-cheat software).
            bool pendingSm = false;
            if (snapshot.CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) &&
                cpu.Confidence != TemperatureConfidence.High)
            {
                (float? smu, bool smuPending, float? lastGood, bool fromSpawn) = ReadRyzenAdjTemperatureCached();
                if (AntiCheatGuard.IsRunning() && fromSpawn)
                {
                    // The spawn fallback must never run while anti-cheat is
                    // active. Keep showing the last real SMU temperature
                    // (labelled as paused) instead of the stale ACPI zone.
                    // In-process library reads are unaffected and stay live.
                    if (lastGood is > 0 and < 120)
                        (reading, source) = (lastGood, "AMD SMU (paused by anti-cheat)");
                    else
                        pendingSm = true;
                }
                else if (smu is > 0 and < 120)
                    (reading, source) = (smu, "AMD SMU (RyzenAdj)");
                else if (smuPending)
                    pendingSm = true;
            }
            // While the first SMU read is still in flight, show "--" rather
            // than flashing the stale ACPI value.
            if (reading is null && !pendingSm)
                (reading, source) = (ReadWmiCpuTemperature(), "ACPI firmware (low confidence)");
            // Some systems only expose a stale-looking ACPI thermal zone. It is
            // still the only CPU temperature available, so show it rather than
            // hiding the reading completely.
            reading = Smooth(reading, source);
            snapshot.CpuTemp = reading;
            snapshot.CpuTemperatureSource = reading is null ? "unavailable" : source;
            (float wmiCurrent, float wmiMaximum) = ReadWmiClock();
            if (snapshot.CpuClock is not float hardwareClock || hardwareClock <= 0)
            {
                float liveClock = ReadPerformanceClock();
                snapshot.CpuClock = liveClock > 0f ? liveClock : wmiCurrent;
            }

            if (snapshot.CpuClock is float currentClock && currentClock > 0f)
                peakCpuClock = Math.Max(peakCpuClock, currentClock);
            float maximumClock = Math.Max(Math.Max(wmiMaximum, snapshot.CpuMaxClock ?? 0f), peakCpuClock);
            snapshot.CpuMaxClock = maximumClock > 0f ? MathF.Ceiling(maximumClock / 50f) * 50f : 0f;

            var info = new ComputerInfo();
            snapshot.MemoryTotalGb = info.TotalPhysicalMemory / (1024.0 * 1024 * 1024);
            snapshot.MemoryUsedGb = snapshot.MemoryTotalGb -
                                    (info.AvailablePhysicalMemory / (1024.0 * 1024 * 1024));
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException
                                      or System.ComponentModel.Win32Exception)
        {
            // Partial snapshots are still useful.
        }

        snapshot.Temperatures = snapshot.Temperatures
            .GroupBy(t => t.Name)
            .Select(g => g.First())
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        snapshot.DeviceTemperatures = SensorSelection.SelectDeviceTemperatures(snapshot.Temperatures);
        snapshot.GpuTemp = SensorSelection.SelectGpuTemperature(snapshot.Temperatures) ?? snapshot.GpuTemp;

        if ((DateTime.Now - lastDiagnostic).TotalSeconds > 30)
        {
            lastDiagnostic = DateTime.Now;
            WriteDiagnostics(snapshot);
        }

        Updated?.Invoke(this, snapshot);

        if (settings.HighTempAlertEnabled && snapshot.CpuTemp is float temp &&
            temp >= settings.HighTempThresholdC && (DateTime.Now - lastAlert).TotalMinutes > 2)
        {
            lastAlert = DateTime.Now;
            HighTemperature?.Invoke(this, temp);
        }
    }

    private static void Walk(IHardware hardware, SensorSnapshot snapshot)
    {
        try { hardware.Update(); }
        catch { /* one failing device must not drop the others */ }
        foreach (IHardware sub in hardware.SubHardware)
        {
            try { Walk(sub, snapshot); }
            catch { /* keep the rest of the tree */ }
        }

        bool isCpu = hardware.HardwareType == HardwareType.Cpu;
        bool isGpu = hardware.HardwareType is HardwareType.GpuNvidia
            or HardwareType.GpuAmd or HardwareType.GpuIntel;
        // SuperIO/EC chips sit under the motherboard; their "CPU ..." sensors
        // are a valid fallback when the CPU itself exposes no temperature.
        bool isBoardSensor = hardware.HardwareType is HardwareType.Motherboard
            or HardwareType.SuperIO;

        if (isCpu && snapshot.CpuName == "Unknown CPU")
            snapshot.CpuName = hardware.Name;
        if (isGpu && snapshot.GpuName == "Unknown GPU")
            snapshot.GpuName = hardware.Name;

        foreach (ISensor sensor in hardware.Sensors)
        {
            if (sensor.Value is not float value)
                continue;

            if (isCpu)
            {
                if (sensor.SensorType == SensorType.Temperature && value > 0 && value < 120)
                    snapshot.CpuTemperatureCandidates.Add((sensor.Name, value));
                else if (sensor.SensorType == SensorType.Load)
                    snapshot.CpuLoad = Max(snapshot.CpuLoad, value);
                else if (sensor.SensorType == SensorType.Power &&
                         sensor.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
                    snapshot.CpuPower = Max(snapshot.CpuPower, value);
                else if (sensor.SensorType == SensorType.Clock && value > 0)
                {
                    snapshot.CpuClock = Max(snapshot.CpuClock, value);
                    snapshot.CpuMaxClock = Max(snapshot.CpuMaxClock, value);
                }
            }
            else if (isGpu)
            {
                if (sensor.SensorType == SensorType.Temperature)
                    snapshot.GpuTemp = Max(snapshot.GpuTemp, value);
                else if (sensor.SensorType == SensorType.Load)
                    snapshot.GpuLoad = Max(snapshot.GpuLoad, value);
                else if (sensor.SensorType == SensorType.Power)
                    snapshot.GpuPower = Max(snapshot.GpuPower, value);
            }
            else if (isBoardSensor &&
                     sensor.SensorType == SensorType.Temperature &&
                     value > 0 && value < 120 &&
                     sensor.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
            {
                snapshot.CpuTemperatureCandidates.Add((sensor.Name, value));
            }

            if (sensor.SensorType == SensorType.Temperature && value > 0 && value < 120)
            {
                // CPU sensors get an explicit "CPU" prefix: names like
                // "Core (Tctl/Tdie)" contain no "CPU", which would otherwise
                // make them show up as a device row and pollute the
                // GPU/SSD cross-check in CpuTemperature.Select.
                string label = isCpu
                    ? sensor.Name.StartsWith("CPU", StringComparison.OrdinalIgnoreCase)
                        ? sensor.Name
                        : $"CPU {sensor.Name}"
                    : sensor.Name.Contains('(') ? sensor.Name : $"{hardware.Name} {sensor.Name}";
                snapshot.Temperatures.Add((label, value));
            }

            if (sensor.SensorType == SensorType.Fan)
                snapshot.FanRpm = Max(snapshot.FanRpm, value);
        }
    }

    private string lastTemperatureSource = string.Empty;

    private float? Smooth(float? value, string source)
    {
        if (value is null)
        {
            cpuHistory.Clear();
            lastTemperatureSource = string.Empty;
            return null;
        }
        // Never blend samples from different sources (e.g. SMU then ACPI).
        if (!string.Equals(source, lastTemperatureSource, StringComparison.Ordinal))
        {
            cpuHistory.Clear();
            lastTemperatureSource = source;
        }
        cpuHistory.Enqueue(value.Value);
        while (cpuHistory.Count > 5)
            cpuHistory.Dequeue();
        float[] sorted = cpuHistory.OrderBy(v => v).ToArray();
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 0
            ? (sorted[middle - 1] + sorted[middle]) / 2f
            : sorted[middle];
    }

    /// <summary>
    /// Returns the last SMU reading and refreshes it on a background thread.
    /// Spawning ryzenadj takes tens to hundreds of milliseconds (up to the
    /// timeout), which must never block the UI thread.
    /// </summary>
    private (float? Value, bool Pending, float? LastGood, bool FromSpawn) ReadRyzenAdjTemperatureCached()
    {
        lock (smuLock)
        {
            double age = smuTimestamp == 0
                ? double.PositiveInfinity
                : (Environment.TickCount64 - smuTimestamp) / 1000.0;
            // Back off after failures so an unavailable SMU is not retried
            // (and all processes enumerated) every two seconds forever.
            double retryAfter = smuFailures == 0
                ? 2
                : Math.Min(30, Math.Pow(2, Math.Min(smuFailures, 5)));
            if (!smuReading && age > retryAfter)
            {
                smuReading = true;
                _ = Task.Run(ReadSmuInBackground);
            }
            float? value = age <= Math.Max(10, retryAfter + 10) ? smuTemperature : null;
            return (value, !smuAttempted && value is null, smuTemperature, smuFromSpawn);
        }
    }

    private void ReadSmuInBackground()
    {
        float? value = null;
        bool fromSpawn = true;
        try { (value, fromSpawn) = ReadRyzenAdjTemperature(); }
        finally
        {
            lock (smuLock)
            {
                if (value is > 0 and < 120)
                {
                    smuTemperature = value;
                    smuFromSpawn = fromSpawn;
                    smuFailures = 0;
                }
                else
                {
                    // Keep the last good value; it stays valid for a while.
                    smuFailures = Math.Min(smuFailures + 1, 6);
                }
                smuTimestamp = Environment.TickCount64;
                smuAttempted = true;
                smuReading = false;
            }
        }
    }

    /// <summary>
    /// Reads the SMU temperature. Prefers the in-process libryzenadj API (no
    /// child process, so no ryzenadj.exe for anti-cheat to flag and no spawn
    /// cost); falls back to the guarded ryzenadj.exe spawn only when the
    /// library is unavailable. Read-only: no set_* settings are ever called.
    /// </summary>
    private static (float? Value, bool FromSpawn) ReadRyzenAdjTemperature()
    {
        float? inProcess = ReadSmuInProcess();
        if (inProcess is > 0 and < 120)
            return (inProcess, false);
        return (ReadRyzenAdjTemperatureViaSpawn(), true);
    }

    // libryzenadj delegates (ryzenadj.h). The library handle is created once
    // and only ever used from the background SMU thread.
    private delegate IntPtr InitRyzenAdjDelegate();
    private delegate void CleanupRyzenAdjDelegate(IntPtr handle);
    private delegate int TableDelegate(IntPtr handle);
    private delegate float GetCoreTempDelegate(IntPtr handle, uint core);

    private static readonly object smuLibLock = new();
    private static IntPtr smuLibrary;
    private static IntPtr smuHandle;
    private static bool smuLibTried;
    private static TableDelegate? smuRefreshTable;
    private static GetCoreTempDelegate? smuGetCoreTemp;
    private static CleanupRyzenAdjDelegate? smuCleanup;

    private static float? ReadSmuInProcess()
    {
        try
        {
            lock (smuLibLock)
            {
                if (!smuLibTried)
                {
                    smuLibTried = true;
                    string directory = Path.Combine(AppContext.BaseDirectory, "RyzenAdj");
                    string libraryPath = Path.Combine(directory, "libryzenadj.dll");
                    if (!File.Exists(libraryPath))
                        return null;
                    // WinRing0 is a dependency of the library and lives in the
                    // same folder; load it explicitly so resolution succeeds.
                    NativeLibrary.Load(Path.Combine(directory, "WinRing0x64.dll"));
                    smuLibrary = NativeLibrary.Load(libraryPath);
                    smuHandle = Marshal.GetDelegateForFunctionPointer<InitRyzenAdjDelegate>(
                        NativeLibrary.GetExport(smuLibrary, "init_ryzenadj"))();
                    if (smuHandle == IntPtr.Zero)
                        return null;
                    var initTable = Marshal.GetDelegateForFunctionPointer<TableDelegate>(
                        NativeLibrary.GetExport(smuLibrary, "init_table"));
                    smuRefreshTable = Marshal.GetDelegateForFunctionPointer<TableDelegate>(
                        NativeLibrary.GetExport(smuLibrary, "refresh_table"));
                    smuGetCoreTemp = Marshal.GetDelegateForFunctionPointer<GetCoreTempDelegate>(
                        NativeLibrary.GetExport(smuLibrary, "get_core_temp"));
                    smuCleanup = Marshal.GetDelegateForFunctionPointer<CleanupRyzenAdjDelegate>(
                        NativeLibrary.GetExport(smuLibrary, "cleanup_ryzenadj"));
                    initTable(smuHandle);
                }
                if (smuHandle == IntPtr.Zero || smuRefreshTable is null || smuGetCoreTemp is null)
                    return null;
                if (smuRefreshTable(smuHandle) != 0)
                    return null;

                float best = 0;
                bool any = false;
                uint cores = (uint)Math.Min(16, Math.Max(1, Environment.ProcessorCount));
                for (uint core = 0; core < cores; core++)
                {
                    float temperature = smuGetCoreTemp(smuHandle, core);
                    if (temperature > 0 && temperature < 120 && !float.IsNaN(temperature))
                    {
                        best = any ? Math.Max(best, temperature) : temperature;
                        any = true;
                    }
                }
                return any ? best : null;
            }
        }
        catch
        {
            // Library unavailable or SMU unreadable; the spawn fallback applies.
            return null;
        }
    }

    private static void CleanupSmuLibrary()
    {
        lock (smuLibLock)
        {
            try
            {
                if (smuHandle != IntPtr.Zero)
                {
                    smuCleanup?.Invoke(smuHandle);
                    smuHandle = IntPtr.Zero;
                }
                if (smuLibrary != IntPtr.Zero)
                {
                    NativeLibrary.Free(smuLibrary);
                    smuLibrary = IntPtr.Zero;
                }
            }
            catch { /* cleanup is best effort */ }
        }
    }

    private static float? ReadRyzenAdjTemperatureViaSpawn()
    {
        // Easy Anti-Cheat, BattlEye and Vanguard block ryzenadj.exe and close
        // protected games mid-match when it appears. Never spawn it while any
        // of them is running; the fallback chain below still supplies a value.
        // Keep this guard before any ryzenadj.exe process start.
        if (AntiCheatGuard.IsRunning())
            return null;
        try
        {
            string directory = Path.Combine(AppContext.BaseDirectory, "RyzenAdj");
            string executable = Path.Combine(directory, "ryzenadj.exe");
            if (!File.Exists(executable))
                return null;
            var start = new ProcessStartInfo(executable, "-i")
            {
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using Process? process = Process.Start(start);
            if (process is null)
                return null;
            // Drain both pipes while waiting: reading stdout to the end can
            // block forever if stderr fills its buffer, and a hung ryzenadj
            // must not stall the monitoring timer.
            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already exited */ }
                return null;
            }
            string output = outputTask.GetAwaiter().GetResult();
            _ = errorTask.GetAwaiter().GetResult();
            Match match = Regex.Match(output, @"THM\s+VALUE\s+CORE\s*\|\s*(-?[\d.]+)",
                RegexOptions.IgnoreCase);
            if (match.Success && float.TryParse(match.Groups[1].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float value))
                return value;
        }
        catch
        {
            // RyzenAdj is optional; other sources remain available.
        }
        return null;
    }

    private static float? ReadWmiCpuTemperature()
    {
        try
        {
            var zones = new List<(string Name, double Celsius)>();
            using var searcher = new ManagementObjectSearcher(
                @"root\wmi", "SELECT CurrentTemperature, InstanceName FROM MSAcpi_ThermalZoneTemperature");
            foreach (ManagementObject obj in searcher.Get())
            {
                double kelvinTenths = Convert.ToDouble(obj["CurrentTemperature"]);
                double celsius = kelvinTenths / 10.0 - 273.15;
                if (celsius > 0 && celsius < 120)
                    zones.Add((obj["InstanceName"] as string ?? string.Empty, celsius));
            }
            if (zones.Count == 0)
                return null;

            // Prefer zones that name the CPU; ACPI zones are shared with other
            // components, so averaging everything can mix in a GPU zone.
            List<(string Name, double Celsius)> cpuZones = zones
                .Where(z => z.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var chosen = cpuZones.Count > 0 ? cpuZones : zones;
            return (float)chosen.Average(z => z.Celsius);
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException
                                      or System.Runtime.InteropServices.COMException
                                      or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static float ReadPerformanceClock()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessorFrequency, PercentProcessorPerformance " +
                "FROM Win32_PerfFormattedData_Counters_ProcessorInformation WHERE Name='_Total'");
            foreach (ManagementObject obj in searcher.Get())
            {
                float nominal = Convert.ToSingle(obj["ProcessorFrequency"]);
                float performance = Convert.ToSingle(obj["PercentProcessorPerformance"]);
                float estimated = nominal * performance / 100f;
                if (estimated is > 500f and < 8000f)
                    return estimated;
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException)
        {
            // WMI clock remains the fallback.
        }
        return 0f;
    }

    private static (float Current, float Maximum) ReadWmiClock()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT CurrentClockSpeed, MaxClockSpeed FROM Win32_Processor");
            foreach (ManagementObject obj in searcher.Get())
            {
                float current = Convert.ToSingle(obj["CurrentClockSpeed"]);
                float maximum = Convert.ToSingle(obj["MaxClockSpeed"]);
                if (current > 0)
                    return (current, maximum);
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException)
        {
            // fall through
        }
        return (0, 0);
    }

    private static float? Max(float? current, float value) =>
        current is null || value > current.Value ? value : current;

    private void WriteDiagnostics(SensorSnapshot snapshot)
    {
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCool", "diagnostics.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var lines = new List<string>
            {
                $"=== {DateTime.Now:F} ===",
                $"CPU name: {snapshot.CpuName}",
                $"CPU selected: {snapshot.CpuTemp:0.0} from {snapshot.CpuTemperatureSource}",
                $"CPU clock: {snapshot.CpuClock:0} / {snapshot.CpuMaxClock:0} MHz (max includes observed boost)",
                "CPU candidates:",
            };
            lines.AddRange(snapshot.CpuTemperatureCandidates.Select(c => $"  {c.Name} = {c.Value:0.0}"));
            lines.Add("All temperature sensors:");
            lines.AddRange(snapshot.Temperatures.Select(t => $"  {t.Name} = {t.Value:0.0}"));
            lines.Add("Selected live device temperatures:");
            lines.AddRange(snapshot.DeviceTemperatures.Select(t => $"  {t.Name} = {t.Value:0.0}"));
            lines.Add("ACPI thermal zones:");
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    @"root\wmi", "SELECT * FROM MSAcpi_ThermalZoneTemperature");
                foreach (ManagementObject obj in searcher.Get())
                {
                    lines.Add($"  {obj["InstanceName"]} = {obj["CurrentTemperature"]} " +
                              $"({Convert.ToDouble(obj["CurrentTemperature"]) / 10.0 - 273.15:0.0} C)");
                }
            }
            catch (Exception ex) { lines.Add($"  error: {ex.Message}"); }
            lines.Add("Raw CPU hardware sensors:");
            foreach (IHardware hw in computer.Hardware)
            {
                if (hw.HardwareType != HardwareType.Cpu)
                    continue;
                foreach (ISensor sensor in hw.Sensors)
                    lines.Add($"  {sensor.SensorType} | {sensor.Name} = {sensor.Value?.ToString() ?? "null"}");
            }
            File.WriteAllLines(path, lines);
        }
        catch { /* diagnostics are best-effort */ }
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
        CleanupSmuLibrary();
        try { computer.Close(); }
        catch { /* ignore */ }
    }
}
