namespace JArvIs.Detection.D05;

public static class DomainTools
{
    /// <summary>Deux derniers libellés de l'hôte, ou trois si les deux derniers sont un suffixe à deux niveaux (co.uk…).</summary>
    public static string RegistrableDomain(string host, IReadOnlySet<string> twoLevelSuffixes)
    {
        var labels = host.Trim('.').ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length <= 2) return string.Join('.', labels);

        var lastTwo = labels[^2] + "." + labels[^1];
        return twoLevelSuffixes.Contains(lastTwo)
            ? string.Join('.', labels[^3..])
            : lastTwo;
    }

    /// <summary>Distance de Levenshtein (nombre minimal d'insertions, suppressions et remplacements).</summary>
    public static int Levenshtein(string a, string b)
    {
        if (a == b) return 0;
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}