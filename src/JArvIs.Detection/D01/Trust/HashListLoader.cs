using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Trust;

/// <summary>Lecture partagée des fichiers de hash au format <c>sha256;nom</c>.</summary>
internal static class HashListLoader
{
    public static Dictionary<string, string> Load(string filePath, ILogger logger, string description)
    {
        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (!File.Exists(filePath))
        {
            logger.LogInformation("Fichier {Description} introuvable : {Chemin}.", description, filePath);
            return entries;
        }

        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);

        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                continue;

            var parts = line.Split(';', 2);
            var hash = parts[0].Trim();
            if (hash.Length == 0)
                continue;

            var name = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            entries[hash] = name;
        }

        return entries;
    }
}
