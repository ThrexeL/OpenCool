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
/// sensor names. Covers Intel (CPU Package, PECI, Core Max/Average, Core #N),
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
        var best = Reading.None;
        int bestScore = int.MinValue;

        foreach (var (name, value) in cpuCandidates)
        {
            if (value <= 0 || value >= 120)
                continue;
            Classification classification = Classify(name);
            if (classification.Score == int.MinValue)
                continue;
            if (classification.Score > bestScore ||
                (classification.Score == bestScore && value > (best.Value ?? 0)))
            {
                bestScore = classification.Score;
                best = new Reading(value, name, classification.Confidence);
            }
        }

        if (best.Value is null)
            return Reading.None;

        // A low-confidence reading far below every other device is almost
        // certainly an ambient/board value rather than the CPU die. High and
        // medium confidence readings are never discarded this way: an idle
        // CPU can legitimately be cooler than an SSD.
        if (best.Confidence == TemperatureConfidence.Low)
        {
            float[] others = allTemperatures
                .Where(t => !t.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase))
                .Select(t => t.Value)
                .OrderBy(v => v)
                .ToArray();
            if (others.Length > 0 && best.Value.Value < others[others.Length / 2] - 12)
                return Reading.None;
        }

        return best;
    }

    private static Classification Classify(string name)
    {
        string n = name.ToLowerInvariant();
        if (IsThreshold(n))
            return new(int.MinValue, TemperatureConfidence.None);

        if (n.Contains("tdie")) return new(100, TemperatureConfidence.High);
        if (n.Contains("package")) return new(95, TemperatureConfidence.High);
        if (n.Contains("tctl")) return new(90, TemperatureConfidence.High);
        if (n.Contains("peci")) return new(88, TemperatureConfidence.High);
        if (n.Contains("ccd")) return new(85, TemperatureConfidence.High);
        if (n.Contains("core max")) return new(78, TemperatureConfidence.Medium);
        if (n.Contains("core average")) return new(72, TemperatureConfidence.Medium);
        if (n.Contains("core")) return new(70, TemperatureConfidence.Medium);
        if (n.Contains("diode")) return new(60, TemperatureConfidence.Medium);
        if (IsBoardLevel(n)) return new(10, TemperatureConfidence.Low);
        if (n.Contains("cpu")) return new(50, TemperatureConfidence.Low);
        return new(30, TemperatureConfidence.Low);
    }

    private static bool IsThreshold(string n) =>
        n.Contains("tjmax") || n.Contains("tj max") ||
        n.Contains("temperature limit") || n.Contains("thermal limit") ||
        n.Contains("critical temperature") || n.Contains("warning temperature") ||
        n.Contains("max temperature") || n.Contains("maximum temperature") ||
        n.Contains("min temperature") || n.Contains("minimum temperature");

    private static bool IsBoardLevel(string n) =>
        n.Contains("socket") || n.Contains("motherboard") || n.Contains("ambient") ||
        n.Contains("board") || n.Contains("vrm") || n.Contains("system") ||
        n.Contains("chipset");
}
