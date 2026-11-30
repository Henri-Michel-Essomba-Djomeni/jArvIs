using JArvIs.Core.Models;
using JArvIs.Learning;

namespace JArvIs.Tests.Learning;

internal static class LearningTestData
{
    public static Finding F(string ruleId, Severity severity = Severity.Medium, double confidence = 0.8) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ruleId, severity, confidence, "test");

    public static Incident Inc(params Guid[] eventIds) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, eventIds, Array.Empty<Guid>(), null, null);

    public static SecurityEvent Ev(string kind, DateTimeOffset at, string source = "D02.File",
        IReadOnlyDictionary<string, string>? data = null) =>
        new(Guid.NewGuid(), at, source, kind, null, null, null, data ?? new Dictionary<string, string>());

    /// <summary>Jeu fabriqué par profils, graine fixe : les menaces cumulent des findings graves, les normaux très peu.</summary>
    public static List<TrainingExample> Synthetic(int perClass, int seed)
    {
        var rng = new Random(seed);
        var list = new List<TrainingExample>();
        for (var i = 0; i < perClass; i++)
        {
            var threat = new float[FeatureSchema.Count];
            threat[0] = rng.Next(1, 4);
            threat[2] = rng.Next(0, 3);
            threat[9] = rng.Next(2, 5);
            threat[10] = rng.Next(3, 5);
            threat[11] = (float)(0.7 + rng.NextDouble() * 0.3);
            threat[12] = rng.Next(0, 2);
            threat[13] = 1;
            threat[14] = rng.Next(0, 2);
            list.Add(new TrainingExample(threat, true));

            var normal = new float[FeatureSchema.Count];
            normal[0] = rng.Next(0, 2);
            normal[9] = rng.Next(0, 2);
            normal[10] = rng.Next(0, 3);
            normal[11] = (float)(rng.NextDouble() * 0.6);
            normal[15] = rng.Next(0, 2);
            list.Add(new TrainingExample(normal, false));
        }
        return list;
    }
}
