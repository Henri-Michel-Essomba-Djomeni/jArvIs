namespace JArvIs.Sensors.D02.Files;

/// <summary>Lit le flux NTFS "fichier:Zone.Identifier" (copie locale, chapitre 16.3).</summary>
public static class MotwReader
{
    public static MotwInfo? Read(string path)
    {
        try { return Parse(File.ReadAllText(path + ":Zone.Identifier")); }
        catch (IOException) { return null; }                    // pas de flux, ou fichier déjà supprimé
        catch (UnauthorizedAccessException) { return null; }
    }

    public static MotwInfo? Parse(string text)
    {
        int? zone = null;
        string? host = null, referrer = null;

        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;

            string key = line[..eq].Trim().ToLowerInvariant();
            string value = line[(eq + 1)..].Trim();
            switch (key)
            {
                case "zoneid" when int.TryParse(value, out int z): zone = z; break;
                case "hosturl": host = value; break;
                case "referrerurl": referrer = value; break;
            }
        }
        return zone is null ? null : new MotwInfo(zone.Value, host, referrer);
    }
}
