using OpenCool;

// Power-plan tests need elevation; --sensors-only runs the pure logic checks.
bool sensorsOnly = args.Contains("--sensors-only", StringComparer.OrdinalIgnoreCase);

static string Name(Guid id) => PowerScheme.GetFriendlyName(id);

if (!sensorsOnly)
{
    Console.WriteLine("== Power state before ==");
    Guid start = PowerScheme.GetActiveScheme();
    Console.WriteLine($"active: {start} ({Name(start)})  {PowerScheme.Describe(start)}");

    AppSettings settings = SettingsStore.Load();
    Console.WriteLine($"settings custom={settings.CustomSchemeGuid} previous={settings.PreviousSchemeGuid} original={settings.OriginalSchemeGuid}");
    var controller = new CoolingController(settings);
    Console.WriteLine($"controller active={controller.IsActive} custom={controller.CustomScheme} previous={controller.PreviousScheme} original={controller.OriginalScheme} ({controller.OriginalName})");

    Console.WriteLine("\n== Toggle ON ==");
    try
    {
        controller.Set(true, "test");
        Guid on = PowerScheme.GetActiveScheme();
        Console.WriteLine($"active: {on} ({Name(on)})  controllerActive={controller.IsActive}");
    }
    catch (Exception ex) { Console.WriteLine($"ON failed: {ex.GetType().Name}: {ex.Message}"); }

    Console.WriteLine("\n== Toggle OFF ==");
    try
    {
        controller.Set(false, "test");
        Guid off = PowerScheme.GetActiveScheme();
        Console.WriteLine($"active: {off} ({Name(off)})  controllerActive={controller.IsActive}");
        Console.WriteLine($"rollback to detected original correct: {off == controller.OriginalScheme}");
    }
    catch (Exception ex) { Console.WriteLine($"OFF failed: {ex.GetType().Name}: {ex.Message}"); }

    Console.WriteLine("\n== Schemes ==");
    foreach (Guid scheme in PowerScheme.EnumerateSchemes())
        Console.WriteLine($"  {scheme}  {Name(scheme),-30} {PowerScheme.Describe(scheme)}");
}

Console.WriteLine("\n== Live temperature selection ==");
var temperatureSensors = new List<(string Name, float Value)>
{
    ("WD Blue SN5000 500GB Critical Temperature", 87f),
    ("WD Blue SN5000 500GB Warning Temperature", 83f),
    ("WD Blue SN5000 500GB Temperature #1", 57.9f),
    ("WD Blue SN5000 500GB Composite Temperature", 38f),
    ("WD Blue SN5000 500GB Temperature #2", 34.9f),
    ("HS-SSD-C100 240G Temperature", 50f),
    ("AMD Radeon RX 6600 GPU Hot Spot", 39f),
    ("AMD Radeon RX 6600 GPU Core", 35f),
};
var selected = SensorSelection.SelectDeviceTemperatures(temperatureSensors);
bool liveSelectionCorrect = selected.Count == 3 &&
    selected[0] == ("WD Blue SN5000", 57.9f) &&
    selected[1] == ("HS-SSD-C100 240G", 50f) &&
    selected[2] == ("Radeon RX 6600", 35f) &&
    SensorSelection.SelectGpuTemperature(temperatureSensors) == 35f;
Console.WriteLine($"selected: {string.Join(", ", selected.Select(t => $"{t.Name}={t.Value:0.0}"))}");
Console.WriteLine($"thresholds excluded and live sensors preferred: {liveSelectionCorrect}");
if (!liveSelectionCorrect) Environment.ExitCode = 1;

Console.WriteLine("\n== Anti-cheat guard (suspends the RyzenAdj SMU reader) ==");
bool antiCheatNamesBlocked =
    AntiCheatGuard.IsBlockedProcessName("EasyAntiCheat") &&
    AntiCheatGuard.IsBlockedProcessName("easyanticheat_eos") &&
    AntiCheatGuard.IsBlockedProcessName("BEService") &&
    AntiCheatGuard.IsBlockedProcessName("vgc") &&
    AntiCheatGuard.IsBlockedProcessName("SomeAntiCheatHelper") &&
    AntiCheatGuard.IsBlockedProcessName("BattlEyeLauncher") &&
    AntiCheatGuard.IsBlockedProcessName("EasyAntiCheat_EOS_x64") &&
    !AntiCheatGuard.IsBlockedProcessName("explorer") &&
    !AntiCheatGuard.IsBlockedProcessName("OpenCool");
Console.WriteLine($"known anti-cheat names blocked, normal apps allowed: {antiCheatNamesBlocked}");
Console.WriteLine($"anti-cheat running now: {AntiCheatGuard.IsRunning()}");
if (!antiCheatNamesBlocked) Environment.ExitCode = 1;

Console.WriteLine("\n== CPU temperature selection across CPU families ==");
var cpuCases = new (string Label, (string Name, float Value)[] Cpu,
    (string Name, float Value)[] All, float? Expected, TemperatureConfidence MinConfidence)[]
{
    ("Intel package beats cores",
        [("CPU Package", 62f), ("CPU Core #1", 58f), ("CPU Core #2", 61f), ("Core Max", 61f)],
        [], 62f, TemperatureConfidence.High),
    ("Intel PECI",
        [("CPU PECI", 67f)],
        [], 67f, TemperatureConfidence.High),
    ("AMD Tdie beats Tctl",
        [("Core (Tctl)", 70f), ("Core (Tdie)", 63f)],
        [], 63f, TemperatureConfidence.High),
    ("Tctl alone stays medium confidence",
        [("Core (Tctl)", 55f)],
        [], 55f, TemperatureConfidence.Medium),
    ("Intel P/E cores take the hottest",
        [("P-Core #1", 60f), ("E-Core #3", 55f)],
        [], 60f, TemperatureConfidence.Medium),
    ("Distance to TjMax is not a reading",
        [("Distance to TjMax", 35f), ("Core Max", 61f)],
        [], 61f, TemperatureConfidence.Medium),
    ("AMD combined Tctl/Tdie",
        [("Core (Tctl/Tdie)", 55.5f)],
        [], 55.5f, TemperatureConfidence.High),
    ("AMD CCD chiplets take the hottest",
        [("CCD1 (Tdie)", 54f), ("CCD2 (Tdie)", 57f)],
        [], 57f, TemperatureConfidence.High),
    ("cores only: hottest core wins",
        [("Core #1", 50f), ("Core #2", 71f), ("Core #3", 66f)],
        [], 71f, TemperatureConfidence.Medium),
    ("Core Max over Core Average",
        [("Core Average", 55f), ("Core Max", 61f)],
        [], 61f, TemperatureConfidence.Medium),
    ("firmware thresholds ignored",
        [("TjMax", 100f), ("Temperature Limit", 95f), ("CPU Package", 45f)],
        [], 45f, TemperatureConfidence.High),
    ("socket sensor is low confidence",
        [("CPU Socket", 38f)],
        [], 38f, TemperatureConfidence.Low),
    ("ambient value rejected against devices",
        [("CPU Temperature", 22f)],
        [("GPU Core", 48f), ("SSD Temperature", 40f)], null, TemperatureConfidence.None),
    ("threshold devices do not skew the cross-check",
        [("CPU Temperature", 30f)],
        [("SSD Temperature", 40f), ("SSD Critical Temperature", 87f)], 30f, TemperatureConfidence.Low),
    ("rejected low candidate falls through to the next",
        [("Temperature", 20f), ("System", 45f)],
        [("GPU Core", 50f)], 45f, TemperatureConfidence.Low),
    ("die temperature kept even below devices",
        [("Core (Tdie)", 30f)],
        [("GPU Core", 48f), ("SSD Temperature", 40f)], 30f, TemperatureConfidence.High),
    ("no CPU sensors at all",
        [],
        [("GPU Core", 48f)], null, TemperatureConfidence.None),
    ("zero and impossible values ignored",
        [("CPU Package", 0f), ("CPU Core #1", 150f), ("CPU Package", 120f)],
        [], null, TemperatureConfidence.None),
};

int cpuFailures = 0;
foreach (var c in cpuCases)
{
    CpuTemperature.Reading r = CpuTemperature.Select(c.Cpu, c.All);
    bool valueOk = c.Expected is null ? r.Value is null : r.Value == c.Expected;
    bool confidenceOk = c.Expected is null
        ? r.Confidence == TemperatureConfidence.None
        : r.Confidence >= c.MinConfidence;
    bool ok = valueOk && confidenceOk;
    if (!ok) cpuFailures++;
    Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {c.Label,-45} value={r.Value,6:0.0} " +
                      $"confidence={r.Confidence,-6} source=\"{r.Source}\"");
}
Console.WriteLine($"CPU temperature cases: {cpuCases.Length - cpuFailures}/{cpuCases.Length} passed");
if (cpuFailures > 0) Environment.ExitCode = 1;
