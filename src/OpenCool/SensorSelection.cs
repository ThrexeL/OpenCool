namespace OpenCool;

/// <summary>
/// Chooses live temperature sensors without confusing firmware thresholds
/// (warning/critical/max values) with actual hardware readings.
/// </summary>
internal static class SensorSelection
{
    public static List<(string Name, float Value)> SelectDeviceTemperatures(
        IEnumerable<(string Name, float Value)> temperatures)
    {
        return temperatures
            .Where(t => !t.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
            .Where(t => !IsThresholdTemperature(t.Name))
            .GroupBy(t => FriendlyDeviceName(t.Name))
            .Select(group => (Name: group.Key, Value: group
                .OrderByDescending(t => LiveTemperaturePriority(t.Name))
                .ThenByDescending(t => t.Value)
                .First().Value))
            .OrderBy(t => DevicePriority(t.Name))
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
    }

    public static float? SelectGpuTemperature(IEnumerable<(string Name, float Value)> temperatures)
    {
        var reading = temperatures
            .Where(t => t.Name.Contains("GPU", StringComparison.OrdinalIgnoreCase))
            .Where(t => !IsThresholdTemperature(t.Name))
            .OrderByDescending(t => LiveTemperaturePriority(t.Name))
            .ThenByDescending(t => t.Value)
            .FirstOrDefault();
        return reading.Name is null ? null : reading.Value;
    }

    public static bool IsThresholdTemperature(string name)
    {
        string[] markers =
        {
            "Critical Temperature", "Warning Temperature", "Maximum Temperature",
            "Max Temperature", "Minimum Temperature", "Min Temperature",
            "Temperature Limit", "Thermal Limit", "TjMax", "Tjmax",
            "Distance to TjMax",
        };
        return markers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }

    private static int LiveTemperaturePriority(string name)
    {
        if (name.Contains("GPU Core", StringComparison.OrdinalIgnoreCase)) return 100;
        if (name.Contains("Temperature #1", StringComparison.OrdinalIgnoreCase)) return 90;
        if (name.EndsWith(" Temperature", StringComparison.OrdinalIgnoreCase)) return 80;
        if (name.Contains("Composite Temperature", StringComparison.OrdinalIgnoreCase)) return 70;
        if (name.Contains("Temperature #2", StringComparison.OrdinalIgnoreCase)) return 60;
        if (name.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase)) return 50;
        return 10;
    }

    private static int DevicePriority(string name)
    {
        if (name.StartsWith("WD Blue SN5000", StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith("HS-SSD-C100", StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.Contains("Radeon RX 6600", StringComparison.OrdinalIgnoreCase)) return 2;
        if (name.Contains("GPU", StringComparison.OrdinalIgnoreCase)) return 3;
        return 9;
    }

    private static string FriendlyDeviceName(string name)
    {
        string n = name;
        if (n.Contains("WD Blue SN5000", StringComparison.OrdinalIgnoreCase)) return "WD Blue SN5000";
        if (n.Contains("HS-SSD-C100", StringComparison.OrdinalIgnoreCase)) return "HS-SSD-C100 240G";
        if (n.Contains("CT500BX500", StringComparison.OrdinalIgnoreCase)) return "CT500BX500SSD1";
        if (n.Contains("Radeon RX 6600", StringComparison.OrdinalIgnoreCase)) return "Radeon RX 6600";
        if (n.Contains("GPU", StringComparison.OrdinalIgnoreCase)) return "GPU";
        foreach (string suffix in new[] { " Composite Temperature", " Warning Temperature",
                     " Critical Temperature", " Temperature #1", " Temperature #2", " Temperature" })
            n = n.Replace(suffix, "", StringComparison.OrdinalIgnoreCase);
        return n.Length > 28 ? n[..28] : n;
    }
}
