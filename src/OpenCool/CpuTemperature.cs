namespace OpenCool;

internal enum TemperatureConfidence
{
    None,
    Low,
    Medium,
    High,
}

/// <summary>
/// Chooses the most trustworthy CPU temperature from LibreHardwareMonitor
/// sensor names. Covers Intel (CPU Package, PECI, Core Max/Average, P/E cores),
/// AMD (Tctl/Tdie, CCD, APU) and generic/SuperIO CPU sensors, and ignores
/// firmware thresholds such as TjMax or "Critical Temperature".
/// </summary>
internal static class CpuTemperature
{
    public readonly record struct Reading(float? Value, string Source, TemperatureConfidence Confidence)
    {
        public static readonly Reading None = new(null, string.Empty, TemperatureConfidence.None);
    }

    private readonly record struct Classification(int Score, TemperatureConfidence Confidence);

    public static Reading Select(
        IEnumerable<(string Name, float Value)> cpuCandidates,
        IEnumerable<(string Name, float Value)> allTemperatures)
    {
        var ranked = new List<(int Score, TemperatureConfidence Confidence, string Name, float Value)>();
        foreach (var (name, value) in cpuCandidates)
        {
            if (value <= 0 || value >= 120 || SensorSelection.IsThresholdTemperature(name))
                continue;
            Classification classification = Classify(name);
            if (classification.Score == int.MinValue)
                continue;
            ranked.Add((classification.Score, classification.Confidence, name, value));
        }
        if (ranked.Count == 0)
            return Reading.None;

        // Best sensor first; within the same rank the hottest core wins.
        ranked.Sort((a, b) => a.Score != b.Score
            ? b.Score.CompareTo(a.Score)
            : b.Value.CompareTo(a.Value));

        // Median of the other devices, with firmware thresholds excluded so a
        // "Critical Temperature" of 87 °C cannot skew the comparison.
        float? otherMedian = Median(allTemperatures
            .Where(t => !t.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
            .Where(t => !SensorSelection.IsThresholdTemperature(t.Name))
            .Select(t => t.Value));

        foreach (var candidate in ranked)
        {
            // A low-confidence reading far below every other device is almost
            // certainly an ambient/board value rather than the CPU die. High
            // and medium confidence readings are never discarded this way: an
            // idle CPU can legitimately be cooler than an SSD.
            if (candidate.Confidence == TemperatureConfidence.Low &&
                otherMedian is float median && candidate.Value < median - 12)
                continue;
            return new Reading(candidate.Value, candidate.Name, candidate.Confidence);
        }
        return Reading.None;
    }

    private static float? Median(IEnumerable<float> values)
    {
        float[] sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0)
            return null;
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 0
            ? (sorted[middle - 1] + sorted[middle]) / 2f
            : sorted[middle];
    }

    private static Classification Classify(string name)
    {
        string n = name.ToLowerInvariant();
        if (SensorSelection.IsThresholdTemperature(n))
            return new(int.MinValue, TemperatureConfidence.None);

        if (n.Contains("tdie")) return new(100, TemperatureConfidence.High);
        if (n.Contains("package")) return new(95, TemperatureConfidence.High);
        // Tctl carries a +27 °C offset on some Zen parts, so it is only a
        // medium-confidence reading and does not suppress the SMU reader.
        if (n.Contains("tctl")) return new(90, TemperatureConfidence.Medium);
        if (n.Contains("peci")) return new(88, TemperatureConfidence.High);
        if (n.Contains("ccd")) return new(85, TemperatureConfidence.High);
        if (n.Contains("core max")) return new(78, TemperatureConfidence.Medium);
        if (n.Contains("core average")) return new(72, TemperatureConfidence.Medium);
        if (n.Contains("atom")) return new(68, TemperatureConfidence.Medium);
        if (n.Contains("core")) return new(70, TemperatureConfidence.Medium);
        if (n.Contains("diode")) return new(60, TemperatureConfidence.Medium);
        if (IsBoardLevel(n)) return new(10, TemperatureConfidence.Low);
        if (n.Contains("cpu")) return new(50, TemperatureConfidence.Low);
        return new(30, TemperatureConfidence.Low);
    }

    private static bool IsBoardLevel(string n) =>
        n.Contains("socket") || n.Contains("motherboard") || n.Contains("ambient") ||
        n.Contains("board") || n.Contains("vrm") || n.Contains("system") ||
        n.Contains("chipset");
}
