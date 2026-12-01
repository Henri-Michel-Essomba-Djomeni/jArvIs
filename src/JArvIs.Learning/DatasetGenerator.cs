using System.Globalization;
using JArvIs.Core.Paths;
using JArvIs.Learning.Dataset;

namespace JArvIs.Learning;

/// <summary>
/// Génère les jeux d'entraînement et de validation « or » synthétiques par profils (chapitre 14.2),
/// avec graine fixe déterministe, garantie anti-fuite et écriture atomique.
/// </summary>
public sealed class DatasetGenerator
{
    private const int MinTotalExamples = 400;
    private const int MinPerClassTotal = 100;
    private const int MinPerClassGold = 30;
    private const int MinThreatsPerScenarioInTrain = 15;
    private const double MinHardNormalFraction = 0.15;
    private const int MaxSamplingAttemptsFactor = 200;

    /// <summary>Génère de façon synchrone les fichiers train.jsonl et gold.jsonl selon les options fournies.</summary>
    public DatasetSummary Generate(DatasetOptions? options = null, JArvIsPaths? paths = null)
    {
        var opts = options ?? new DatasetOptions();
        var plan = BuildPlan(opts);

        var (outputDir, trainPath, goldPath) = ResolvePaths(opts.OutputDirectory, paths);
        EnsureOutputDirectory(outputDir);

        var preservedReal = ReadPreservedNonSynthetic(trainPath);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var rng = new Random(opts.Seed);

        List<TrainingExample> goldExamples;
        bool goldCreated;

        if (File.Exists(goldPath))
        {
            goldExamples = ExampleFile.Read(goldPath).ToList();
            goldCreated = false;
        }
        else
        {
            goldExamples = [];
            goldCreated = true;
        }

        // Toutes les clés présentes dans gold sont strictement interdites dans train (anti-fuite).
        var goldKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in goldExamples)
        {
            var key = ComputeKey(g);
            goldKeys.Add(key);
            seenKeys.Add(key);
        }

        // Conserver les lignes réelles ("scenario", "feedback", etc.) hors fuite avec gold.
        var filteredReal = new List<TrainingExample>();
        foreach (var real in preservedReal)
        {
            var key = ComputeKey(real);
            if (!goldKeys.Contains(key) && seenKeys.Add(key))
                filteredReal.Add(real);
        }

        var profileCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var scenarioCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var trainScenarioCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var hardNormalCount = 0;

        if (goldCreated)
        {
            var goldSampled = SamplePlannedExamples(
                plan.GoldAllocation,
                rng,
                seenKeys,
                profileCounts,
                scenarioCounts,
                trainScenarioCounts: null,
                ref hardNormalCount);

            goldExamples.AddRange(goldSampled);
            ShuffleInPlace(goldExamples, rng);
        }

        var trainSampled = SamplePlannedExamples(
            plan.TrainAllocation,
            rng,
            seenKeys,
            profileCounts,
            scenarioCounts,
            trainScenarioCounts,
            ref hardNormalCount);

        ShuffleInPlace(trainSampled, rng);

        var trainExamples = new List<TrainingExample>(trainSampled.Count + filteredReal.Count);
        trainExamples.AddRange(trainSampled);
        trainExamples.AddRange(filteredReal);

        // Comptabiliser également les scénarios des éventuelles lignes réelles conservées dans train.
        foreach (var real in filteredReal)
        {
            if (real.Label && !string.IsNullOrEmpty(real.Scenario))
                Increment(trainScenarioCounts, real.Scenario);
        }

        if (goldCreated)
            WriteAtomic(goldPath, goldExamples);

        WriteAtomic(trainPath, trainExamples);

        return new DatasetSummary(
            Seed: opts.Seed,
            TrainFilePath: trainPath,
            GoldFilePath: goldPath,
            TotalGenerated: (goldCreated ? goldExamples.Count : 0) + trainSampled.Count,
            TrainCount: trainExamples.Count,
            GoldCount: goldExamples.Count,
            PreservedRealCount: filteredReal.Count,
            TrainThreatCount: trainExamples.Count(e => e.Label),
            TrainNormalCount: trainExamples.Count(e => !e.Label),
            GoldThreatCount: goldExamples.Count(e => e.Label),
            GoldNormalCount: goldExamples.Count(e => !e.Label),
            HardNormalCount: hardNormalCount,
            GoldCreated: goldCreated,
            CountsByProfile: profileCounts,
            CountsByScenario: scenarioCounts,
            TrainCountsByScenario: trainScenarioCounts);
    }

    /// <summary>Version asynchrone annulable de la génération de jeu de données.</summary>
    public Task<DatasetSummary> GenerateAsync(
        DatasetOptions? options = null,
        JArvIsPaths? paths = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Generate(options, paths), ct);
    }

    private sealed record GenerationPlan(
        List<(IncidentProfile Profile, int Count)> TrainAllocation,
        List<(IncidentProfile Profile, int Count)> GoldAllocation);

    private static GenerationPlan BuildPlan(DatasetOptions opts)
    {
        if (opts.TotalExamples < MinTotalExamples)
            throw new ArgumentException(
                $"Le nombre total d'exemples ({opts.TotalExamples}) est inférieur au minimum imposé ({MinTotalExamples}).",
                nameof(opts));

        if (opts.ThreatRatio <= 0.0 || opts.ThreatRatio >= 1.0)
            throw new ArgumentException(
                $"La proportion de menaces ({opts.ThreatRatio}) doit être strictement comprise entre 0 et 1.",
                nameof(opts));

        if (opts.GoldFraction <= 0.0 || opts.GoldFraction >= 1.0)
            throw new ArgumentException(
                $"La proportion du jeu or ({opts.GoldFraction}) doit être strictement comprise entre 0 et 1.",
                nameof(opts));

        if (opts.HardNormalRatio < MinHardNormalFraction || opts.HardNormalRatio > 1.0)
            throw new ArgumentException(
                $"La proportion de normaux difficiles ({opts.HardNormalRatio:P0}) doit être d'au moins 15 %.",
                nameof(opts));

        var totalThreats = (int)Math.Round(opts.TotalExamples * opts.ThreatRatio);
        var totalNormals = opts.TotalExamples - totalThreats;

        if (totalThreats < MinPerClassTotal || totalNormals < MinPerClassTotal)
            throw new ArgumentException(
                $"Chaque classe doit compter au moins {MinPerClassTotal} exemples " +
                $"(obtenu : {totalThreats} menaces, {totalNormals} normaux).",
                nameof(opts));

        var goldThreats = (int)Math.Round(totalThreats * opts.GoldFraction);
        var goldNormals = (int)Math.Round(totalNormals * opts.GoldFraction);

        if (goldThreats < MinPerClassGold || goldNormals < MinPerClassGold)
            throw new ArgumentException(
                $"Le jeu or doit contenir au moins {MinPerClassGold} exemples de chaque classe " +
                $"(obtenu : {goldThreats} menaces, {goldNormals} normaux). Augmentez --total ou goldFraction.",
                nameof(opts));

        var trainThreats = totalThreats - goldThreats;
        var trainNormals = totalNormals - goldNormals;

        if (trainThreats < MinPerClassTotal || trainNormals < MinPerClassTotal)
            throw new ArgumentException(
                $"Le jeu d'entraînement doit conserver au moins {MinPerClassTotal} exemples par classe " +
                $"après extraction du jeu or (obtenu : {trainThreats} menaces, {trainNormals} normaux).",
                nameof(opts));

        var threatProfiles = DatasetProfileCatalog.ThreatProfiles;
        var minThreatsRequiredInTrain = threatProfiles.Count * MinThreatsPerScenarioInTrain;
        if (trainThreats < minThreatsRequiredInTrain)
            throw new ArgumentException(
                $"Impossible de garantir {MinThreatsPerScenarioInTrain} menaces par scénario (S1..S6) dans train.jsonl " +
                $"après extraction du jeu or ({trainThreats} menaces disponibles pour {threatProfiles.Count} scénarios, minimum {minThreatsRequiredInTrain}).",
                nameof(opts));

        var trainAllocation = new List<(IncidentProfile, int)>();
        var goldAllocation = new List<(IncidentProfile, int)>();

        AddEvenly(trainAllocation, threatProfiles, trainThreats);
        AddEvenly(goldAllocation, threatProfiles, goldThreats);

        var trainHardNormals = Math.Clamp((int)Math.Ceiling(trainNormals * opts.HardNormalRatio), 0, trainNormals);
        var trainStdNormals = trainNormals - trainHardNormals;
        AddEvenly(trainAllocation, DatasetProfileCatalog.HardNormalProfiles, trainHardNormals);
        AddEvenly(trainAllocation, DatasetProfileCatalog.StandardNormalProfiles, trainStdNormals);

        var goldHardNormals = Math.Clamp((int)Math.Ceiling(goldNormals * opts.HardNormalRatio), 0, goldNormals);
        var goldStdNormals = goldNormals - goldHardNormals;
        AddEvenly(goldAllocation, DatasetProfileCatalog.HardNormalProfiles, goldHardNormals);
        AddEvenly(goldAllocation, DatasetProfileCatalog.StandardNormalProfiles, goldStdNormals);

        return new GenerationPlan(trainAllocation, goldAllocation);
    }

    private static void AddEvenly(
        List<(IncidentProfile Profile, int Count)> target,
        IReadOnlyList<IncidentProfile> profiles,
        int total)
    {
        if (total <= 0 || profiles.Count == 0)
            return;

        var baseCount = total / profiles.Count;
        var remainder = total % profiles.Count;
        for (var i = 0; i < profiles.Count; i++)
        {
            var count = baseCount + (i < remainder ? 1 : 0);
            if (count > 0)
                target.Add((profiles[i], count));
        }
    }

    private static List<TrainingExample> SamplePlannedExamples(
        IReadOnlyList<(IncidentProfile Profile, int Count)> allocation,
        Random rng,
        HashSet<string> seenKeys,
        Dictionary<string, int> profileCounts,
        Dictionary<string, int> scenarioCounts,
        Dictionary<string, int>? trainScenarioCounts,
        ref int hardNormalCount)
    {
        var list = new List<TrainingExample>();
        foreach (var (profile, count) in allocation)
        {
            for (var i = 0; i < count; i++)
            {
                var sample = SampleUnique(profile, rng, seenKeys);
                list.Add(sample);
                Increment(profileCounts, profile.Name);

                if (profile.IsHardNormal)
                    hardNormalCount++;

                if (!string.IsNullOrEmpty(sample.Scenario))
                {
                    Increment(scenarioCounts, sample.Scenario);
                    if (trainScenarioCounts is not null)
                        Increment(trainScenarioCounts, sample.Scenario);
                }
            }
        }

        return list;
    }

    private static TrainingExample SampleUnique(IncidentProfile profile, Random rng, HashSet<string> seenKeys)
    {
        var maxAttempts = MaxSamplingAttemptsFactor;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var candidate = profile.Sample(rng);
            var key = ComputeKey(candidate);
            if (seenKeys.Add(key))
                return candidate;
        }

        throw new InvalidOperationException(
            $"Impossible de générer un vecteur unique supplémentaire pour le profil '{profile.Name}' sans doublon.");
    }

    private static IReadOnlyList<TrainingExample> ReadPreservedNonSynthetic(string trainPath)
    {
        if (!File.Exists(trainPath))
            return [];

        return ExampleFile.Read(trainPath)
            .Where(e => !string.Equals(e.Source, "synthetic", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static (string OutputDir, string TrainPath, string GoldPath) ResolvePaths(
        string? outputDirectory,
        JArvIsPaths? paths)
    {
        if (outputDirectory is not null)
        {
            if (string.IsNullOrWhiteSpace(outputDirectory))
                throw new ArgumentException("Le dossier de sortie ne peut pas être vide.", nameof(outputDirectory));

            var full = ValidateFullPath(outputDirectory);
            return (full, Path.Combine(full, "train.jsonl"), Path.Combine(full, "gold.jsonl"));
        }

        var effectivePaths = paths ?? new JArvIsPaths();
        var dataDir = ValidateFullPath(LearningPaths.Data(effectivePaths));
        return (dataDir, LearningPaths.TrainFile(effectivePaths), LearningPaths.GoldFile(effectivePaths));
    }

    private static string ValidateFullPath(string rawPath)
    {
        try
        {
            if (rawPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw new ArgumentException($"Chemin invalide : '{rawPath}'.");

            return Path.GetFullPath(rawPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException($"Chemin de dossier de sortie invalide : '{rawPath}'.", ex);
        }
    }

    private static void EnsureOutputDirectory(string outputDir)
    {
        if (File.Exists(outputDir))
            throw new IOException($"Impossible de créer le dossier '{outputDir}' : un fichier porte déjà ce nom.");

        try
        {
            Directory.CreateDirectory(outputDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new InvalidOperationException($"Impossible de créer le dossier de sortie '{outputDir}' : {ex.Message}", ex);
        }
    }

    private static void WriteAtomic(string destinationPath, IReadOnlyList<TrainingExample> examples)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(destinationPath))!;
        var tempPath = Path.Combine(dir, $".{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            ExampleFile.Write(tempPath, examples);
            File.Move(tempPath, destinationPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Échec d'écriture atomique vers '{destinationPath}' : {ex.Message}", ex);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); }
                catch (IOException) { }
            }
        }
    }

    private static void ShuffleInPlace<T>(IList<T> items, Random rng)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static void Increment(Dictionary<string, int> dict, string key) =>
        dict[key] = dict.GetValueOrDefault(key) + 1;

    private static string ComputeKey(TrainingExample example)
    {
        var parts = new string[example.Features.Count];
        for (var i = 0; i < example.Features.Count; i++)
        {
            var normalized = example.Features[i] == 0f ? 0f : example.Features[i];
            parts[i] = normalized.ToString("G9", CultureInfo.InvariantCulture);
        }

        return $"{(example.Label ? '1' : '0')}|{string.Join(',', parts)}";
    }
}
