namespace JArvIs.Detection.D01.Trust;

/// <summary>
/// Lit le flux NTFS « fichier:Zone.Identifier » pour détecter les fichiers
/// téléchargés depuis Internet (ZoneId=3). Copie locale pour le pilier B :
/// ne crée aucune dépendance vers JArvIs.Sensors (pilier C).
/// </summary>
public sealed class MotwReader : IMotwReader
{
    public bool IsFromInternet(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return false;

            var content = File.ReadAllText(filePath + ":Zone.Identifier");
            return ContainsZoneId3(content);
        }
        catch (IOException)
        {
            // Flux absent, fichier supprimé, système de fichiers non NTFS
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (Exception)
        {
            // Toute autre erreur inattendue : pas de MOTW
            return false;
        }
    }

    internal static bool ContainsZoneId3(string content)
    {
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();

            if (string.Equals(key, "ZoneId", StringComparison.OrdinalIgnoreCase) &&
                value == "3")
            {
                return true;
            }
        }

        return false;
    }
}
