using OpenCool;

static string Name(Guid id) => PowerScheme.GetFriendlyName(id);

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
    !AntiCheatGuard.IsBlockedProcessName("explorer") &&
    !AntiCheatGuard.IsBlockedProcessName("OpenCool");
Console.WriteLine($"known anti-cheat names blocked, normal apps allowed: {antiCheatNamesBlocked}");
Console.WriteLine($"anti-cheat running now: {AntiCheatGuard.IsRunning()}");
if (!antiCheatNamesBlocked) Environment.ExitCode = 1;
