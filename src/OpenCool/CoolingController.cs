namespace OpenCool;

/// <summary>Owns the cooling state and the power-plan rollback contract.</summary>
internal sealed class CoolingController
{
    private readonly AppSettings settings;

    public event EventHandler? StateChanged;

    public bool IsActive { get; private set; }
    public Guid? CustomScheme { get; private set; }
    public Guid? PreviousScheme { get; private set; }
    public Guid? OriginalScheme { get; private set; }

    public CoolingController(AppSettings settings)
    {
        this.settings = settings;
        RefreshState();
    }

    public string Details => CustomScheme is not null
        ? PowerScheme.Describe(CustomScheme.Value)
        : "no cooling plan yet";

    public string OriginalName => OriginalScheme is not null
        ? PowerScheme.GetFriendlyName(OriginalScheme.Value)
        : "Balanced";

    public void RefreshState()
    {
        CustomScheme = Parse(settings.CustomSchemeGuid);
        if (CustomScheme is null || !PowerScheme.SchemeExists(CustomScheme.Value))
            CustomScheme = PowerScheme.FindSchemeByName(PowerScheme.CoolingSchemeName);
        if (CustomScheme is not null)
            settings.CustomSchemeGuid = CustomScheme.Value.ToString();

        PreviousScheme = Parse(settings.PreviousSchemeGuid);
        if (PreviousScheme is not null && !PowerScheme.SchemeExists(PreviousScheme.Value))
            PreviousScheme = null;

        OriginalScheme = Parse(settings.OriginalSchemeGuid);
        if (OriginalScheme is null || !PowerScheme.SchemeExists(OriginalScheme.Value) ||
            PowerScheme.IsCoolingScheme(OriginalScheme.Value))
            OriginalScheme = DetectOriginalScheme();
        settings.OriginalSchemeGuid = OriginalScheme.Value.ToString();

        Guid active = PowerScheme.GetActiveScheme();
        IsActive = CustomScheme is not null && active == CustomScheme.Value;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private Guid DetectOriginalScheme()
    {
        Guid active = PowerScheme.GetActiveScheme();
        if (!PowerScheme.IsCoolingScheme(active))
            return active;

        // The machine is already on a cooling plan (Camomile or our own).
        // Pick the first non-cooling plan, preferring a user-named plan over
        // the stock Balanced plan.
        var candidates = PowerScheme.EnumerateSchemes()
            .Where(s => !PowerScheme.IsCoolingScheme(s))
            .ToList();
        Guid preferred = candidates.FirstOrDefault(s =>
            !string.Equals(PowerScheme.GetFriendlyName(s), "Balanced",
                StringComparison.OrdinalIgnoreCase));
        if (preferred != Guid.Empty)
            return preferred;
        if (candidates.Contains(PowerScheme.Balanced))
            return PowerScheme.Balanced;
        Guid first = candidates.FirstOrDefault();
        return first != Guid.Empty ? first : PowerScheme.Balanced;
    }

    private static Guid? Parse(string? value) =>
        Guid.TryParse(value, out Guid guid) ? guid : null;

    public bool Toggle(string source = "manual")
    {
        Set(!IsActive, source);
        return IsActive;
    }

    public void Set(bool enable, string source)
    {
        if (enable == IsActive)
            return;

        if (enable)
        {
            Guid active = PowerScheme.GetActiveScheme();

            CustomScheme ??= PowerScheme.CreateCoolingScheme();
            settings.CustomSchemeGuid = CustomScheme.Value.ToString();

            // Remember the real user plan, not another cooling plan.
            if (!PowerScheme.IsCoolingScheme(active))
            {
                OriginalScheme = active;
                settings.OriginalSchemeGuid = active.ToString();
            }
            PreviousScheme = active;
            settings.PreviousSchemeGuid = active.ToString();

            PowerScheme.Configure(CustomScheme.Value);
            PowerScheme.SetActiveScheme(CustomScheme.Value);
            IsActive = true;
            settings.LastEnabledBy = source;
        }
        else
        {
            Guid target = OriginalScheme ?? PreviousScheme ?? PowerScheme.Balanced;
            PowerScheme.SetActiveScheme(target);
            IsActive = false;
            settings.LastEnabledBy = null;
        }

        SettingsStore.Save(settings);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetOriginal(Guid scheme)
    {
        OriginalScheme = scheme;
        settings.OriginalSchemeGuid = scheme.ToString();
        SettingsStore.Save(settings);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
