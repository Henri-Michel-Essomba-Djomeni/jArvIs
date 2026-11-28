namespace JArvIs.Sensors.D02.Registry;

public static class RegistryDiff
{
    /// <summary>
    /// Compare deux relevés. Le premier tour (previous = null) sert de référence : aucun événement.
    /// Les valeurs supprimées ne produisent rien.
    /// </summary>
    public static IReadOnlyList<RegistryValueChange> Compute(
        IReadOnlyDictionary<RegistryValueId, string>? previous,
        IReadOnlyDictionary<RegistryValueId, string> current)
    {
        var changes = new List<RegistryValueChange>();
        if (previous is null) return changes;

        foreach (var (id, value) in current)
        {
            if (!previous.TryGetValue(id, out var old))
                changes.Add(new RegistryValueChange(id.Key, id.ValueName, null, value));
            else if (!string.Equals(old, value, StringComparison.Ordinal))
                changes.Add(new RegistryValueChange(id.Key, id.ValueName, old, value));
        }
        return changes;
    }

    /// <summary>
    /// Relevé incomplet (une clé était illisible) : on garde les anciennes valeurs absentes du nouveau relevé,
    /// pour qu'elles ne soient pas prises pour des valeurs « ajoutées » au tour suivant.
    /// </summary>
    public static Dictionary<RegistryValueId, string> Merge(
        IReadOnlyDictionary<RegistryValueId, string> previous,
        IReadOnlyDictionary<RegistryValueId, string> current)
    {
        var merged = new Dictionary<RegistryValueId, string>();
        foreach (var (id, value) in previous) merged[id] = value;
        foreach (var (id, value) in current) merged[id] = value;
        return merged;
    }

    /// <summary>
    /// Un profil utilisateur qui vient de se charger dans HKEY_USERS (ouverture de session) apporte toutes ses
    /// valeurs Run d'un coup : elles servent de référence, elles ne sont pas des ajouts.
    /// </summary>
    public static IReadOnlyList<RegistryValueChange> IgnoreNewProfiles(
        IReadOnlyList<RegistryValueChange> changes,
        IReadOnlySet<string> previousSids,
        IReadOnlySet<string> currentSids)
    {
        var fresh = currentSids.Where(s => !previousSids.Contains(s)).ToList();
        if (fresh.Count == 0) return changes;

        return changes
            .Where(c => !fresh.Any(s => c.Key.StartsWith(@"HKU\" + s + @"\", StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }
}
