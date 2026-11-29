using System.Globalization;

namespace JArvIs.Response.Safety;

/// <summary>Cible de processus « pid:&lt;n&gt;;start:&lt;horodatage UTC&gt; » (11.5) : la date évite d'agir sur un PID réutilisé.</summary>
public static class ProcessTarget
{
    public static string Format(int processId, DateTimeOffset startUtc) =>
        $"pid:{processId};start:{startUtc.ToUniversalTime():O}";

    /// <summary>La date de démarrage est facultative à la lecture ; une cible mal formée est refusée.</summary>
    public static bool TryParse(string target, out int processId, out DateTimeOffset? startUtc)
    {
        processId = 0;
        startUtc = null;

        var parts = target.Split(';', StringSplitOptions.TrimEntries);
        if (parts.Length > 2 || !parts[0].StartsWith("pid:", StringComparison.Ordinal)) return false;
        if (!int.TryParse(parts[0][4..], NumberStyles.None, CultureInfo.InvariantCulture, out processId)) return false;
        if (parts.Length == 1) return true;

        if (!parts[1].StartsWith("start:", StringComparison.Ordinal)) return false;
        if (!DateTimeOffset.TryParse(parts[1][6..], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var start)) return false;

        startUtc = start;
        return true;
    }
}