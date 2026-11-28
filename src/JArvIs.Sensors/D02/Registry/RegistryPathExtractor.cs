namespace JArvIs.Sensors.D02.Registry;

public static class RegistryPathExtractor
{
    /// <summary>Premier chemin entre guillemets, sinon le texte jusqu'à ".exe" (chapitre 16.6).</summary>
    public static string? Extract(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string v = value.Trim();

        if (v[0] == '"')
        {
            int end = v.IndexOf('"', 1);
            if (end > 1) return v[1..end];
        }

        int exe = v.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe >= 0 ? v[..(exe + 4)] : null;
    }
}
