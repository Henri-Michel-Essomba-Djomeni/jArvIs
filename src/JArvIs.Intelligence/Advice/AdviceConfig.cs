namespace JArvIs.Intelligence.Advice;

/// <summary>Configuration du service de conseils chargée depuis config/advice.json.</summary>
public sealed record AdviceConfig(
    bool Enabled,
    int FrequencyHours,
    AdviceCategories Categories,
    TimeOnly? QuietStart,
    TimeOnly? QuietEnd)
{
    public AdviceConfig()
        : this(
            Enabled: true,
            FrequencyHours: 24,
            Categories: new AdviceCategories(),
            QuietStart: new TimeOnly(22, 0),
            QuietEnd: new TimeOnly(7, 0))
    {
    }

    /// <summary>
    /// Indique si l'heure locale fournie tombe dans la plage d'heures calmes
    /// (borne de début incluse, borne de fin exclue ; supporte le passage de minuit).
    /// </summary>
    public bool IsInQuietHours(TimeOnly localTime)
    {
        if (QuietStart is not { } start || QuietEnd is not { } end || start == end)
            return false;

        return start < end
            ? localTime >= start && localTime < end
            : localTime >= start || localTime < end;
    }
}
