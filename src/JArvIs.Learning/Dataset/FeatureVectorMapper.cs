namespace JArvIs.Learning.Dataset;

/// <summary>
/// Convertit un dictionnaire nom de caractéristique -> valeur en vecteur ordonné selon
/// <see cref="FeatureSchema.Names"/>. Garantit qu'aucun profil ne manipule d'indice brut.
/// </summary>
public static class FeatureVectorMapper
{
    private static readonly HashSet<string> ValidNames =
        new(FeatureSchema.Names, StringComparer.Ordinal);

    /// <summary>
    /// Construit un vecteur de <see cref="FeatureSchema.Count"/> flottants dans l'ordre exact
    /// du schéma. Lève une exception claire si une caractéristique manque, est inconnue ou n'est pas finie.
    /// </summary>
    public static float[] Map(IReadOnlyDictionary<string, float> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        foreach (var kv in values)
        {
            if (!ValidNames.Contains(kv.Key))
                throw new ArgumentException(
                    $"Caractéristique inconnue : '{kv.Key}'. Noms valides : {string.Join(", ", FeatureSchema.Names)}.",
                    nameof(values));

            if (!float.IsFinite(kv.Value))
                throw new ArgumentException(
                    $"Valeur non finie ({kv.Value}) pour la caractéristique '{kv.Key}'.",
                    nameof(values));
        }

        var vector = new float[FeatureSchema.Count];
        for (var i = 0; i < FeatureSchema.Count; i++)
        {
            var name = FeatureSchema.Names[i];
            if (!values.TryGetValue(name, out var value))
                throw new ArgumentException(
                    $"Caractéristique manquante : '{name}'. Toutes les caractéristiques de FeatureSchema.Names sont obligatoires.",
                    nameof(values));

            vector[i] = value;
        }

        return vector;
    }

    /// <summary>Lit une valeur d'un vecteur déjà ordonné à partir de son nom dans FeatureSchema.Names.</summary>
    public static float GetByName(IReadOnlyList<float> vector, string featureName)
    {
        ArgumentNullException.ThrowIfNull(vector);
        if (vector.Count != FeatureSchema.Count)
            throw new ArgumentException(
                $"Vecteur invalide : {vector.Count} valeurs au lieu de {FeatureSchema.Count}.",
                nameof(vector));

        for (var i = 0; i < FeatureSchema.Count; i++)
        {
            if (string.Equals(FeatureSchema.Names[i], featureName, StringComparison.Ordinal))
                return vector[i];
        }

        throw new ArgumentException($"Caractéristique inconnue : '{featureName}'.", nameof(featureName));
    }
}
