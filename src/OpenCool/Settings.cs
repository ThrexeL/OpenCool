using System.Text.Json;

namespace OpenCool;

internal sealed class ProgramRule
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public int CoolOnDelaySeconds { get; set; }
    public int CoolOffDelaySeconds { get; set; }
}

internal sealed class AppSettings
{
    // Cooling / power plan
    public string? CustomSchemeGuid { get; set; }
    public string? PreviousSchemeGuid { get; set; }
    public string? OriginalSchemeGuid { get; set; }
    public string? LastEnabledBy { get; set; }

    // Autopilot
    public bool AutopilotEnabled { get; set; }
    public List<ProgramRule> Programs { get; set; } = new();

    // General
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool PinPopup { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool UseFahrenheit { get; set; }
    public int RefreshIntervalMs { get; set; } = 2000;

    // Overlay
    public bool OverlayEnabled { get; set; }
    public double OverlayOpacity { get; set; } = 0.85;
    public bool OverlayShowCpuTemp { get; set; } = true;
    public bool OverlayShowCpuLoad { get; set; } = true;
    public bool OverlayShowGpuTemp { get; set; } = true;
    public bool OverlayShowGpuLoad { get; set; } = true;
    public bool OverlayShowFan { get; set; } = true;
    public bool OverlayShowClock { get; set; } = true;
    public int OverlayX { get; set; } = 24;
    public int OverlayY { get; set; } = 24;

    // Alerts
    public bool HighTempAlertEnabled { get; set; } = true;
    public double HighTempThresholdC { get; set; } = 85;

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this)) ?? new AppSettings();
}

internal static class SettingsStore
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenCool");
    public static string FilePath => Path.Combine(DirectoryPath, "settings.json");
    public static string SettingsDirectory => DirectoryPath;

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
            return settings ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort persistence.
        }
    }
}
