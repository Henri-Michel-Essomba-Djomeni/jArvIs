using System.Text.Json;
using System.Text.Json.Serialization;

namespace JArvIs.Learning;

/// <summary>Une ligne de train.jsonl ou gold.jsonl (dossier v1.1, 14.2).</summary>
public sealed record TrainingExample(
    IReadOnlyList<float> Features, bool Label, string Source = "synthetic", string? Scenario = null);

public static class ExampleFile
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private sealed class Line
    {
        [JsonPropertyName("features")] public float[] Features { get; set; } = Array.Empty<float>();
        [JsonPropertyName("label")] public int Label { get; set; }
        [JsonPropertyName("source")] public string? Source { get; set; }
        [JsonPropertyName("scenario")] public string? Scenario { get; set; }
    }

    public static IReadOnlyList<TrainingExample> Read(string path)
    {
        var result = new List<TrainingExample>();
        var number = 0;
        foreach (var raw in File.ReadLines(path))
        {
            number++;
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var line = JsonSerializer.Deserialize<Line>(raw, Options)
                       ?? throw new InvalidDataException($"{path}, ligne {number} : ligne vide ou illisible.");
            if (line.Features.Length != FeatureSchema.Count)
                throw new InvalidDataException(
                    $"{path}, ligne {number} : {line.Features.Length} caractéristiques au lieu de {FeatureSchema.Count} " +
                    "(le schéma a peut-être changé : régénérer le jeu).");
            if (line.Label is not (0 or 1))
                throw new InvalidDataException($"{path}, ligne {number} : label doit valoir 0 ou 1.");

            result.Add(new TrainingExample(line.Features, line.Label == 1, line.Source ?? "synthetic", line.Scenario));
        }
        return result;
    }

    public static void Write(string path, IEnumerable<TrainingExample> examples)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var lines = examples.Select(e => JsonSerializer.Serialize(
            new Line
            {
                Features = e.Features.ToArray(),
                Label = e.Label ? 1 : 0,
                Source = e.Source,
                Scenario = e.Scenario
            }, Options));
        File.WriteAllLines(path, lines);
    }
}
