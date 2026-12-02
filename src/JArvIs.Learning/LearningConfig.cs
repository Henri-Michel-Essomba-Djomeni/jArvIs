using System.Text.Json;

namespace JArvIs.Learning;

/// <summary>config/learning.json (dossier v1.1, 14.4). Fichier absent : valeurs par défaut.</summary>
public sealed record LearningConfig(int MinExamples = 100, int MinPerClass = 30, double MaxAucDrop = 0.02)
{
    public static LearningConfig Load(string path)
    {
        if (!File.Exists(path)) return new LearningConfig();
        try
        {
            return JsonSerializer.Deserialize<LearningConfig>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? new LearningConfig();
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{path} est illisible : {ex.Message}", ex);
        }
    }
}
