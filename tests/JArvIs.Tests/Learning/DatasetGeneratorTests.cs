using System.Security.Cryptography;
using JArvIs.Learning;
using JArvIs.Learning.Dataset;

namespace JArvIs.Tests.Learning;

public sealed class DatasetGeneratorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-dataset-tests-" + Guid.NewGuid());

    public DatasetGeneratorTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string SubDir(string name) => Path.Combine(_root, name);

    [Fact]
    public void SameSeedAndOptions_ProduceByteIdenticalFiles_DifferentSeedProducesDifferentFiles()
    {
        var dirA = SubDir("run-a");
        var dirB = SubDir("run-b");
        var dirC = SubDir("run-c");

        var generator = new DatasetGenerator();
        var summaryA = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 42, OutputDirectory: dirA));
        var summaryB = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 42, OutputDirectory: dirB));
        var summaryC = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 99, OutputDirectory: dirC));

        Assert.Equal(File.ReadAllBytes(summaryA.TrainFilePath), File.ReadAllBytes(summaryB.TrainFilePath));
        Assert.Equal(File.ReadAllBytes(summaryA.GoldFilePath), File.ReadAllBytes(summaryB.GoldFilePath));

        Assert.NotEqual(File.ReadAllBytes(summaryA.TrainFilePath), File.ReadAllBytes(summaryC.TrainFilePath));
        Assert.NotEqual(File.ReadAllBytes(summaryA.GoldFilePath), File.ReadAllBytes(summaryC.GoldFilePath));
    }

    [Fact]
    public async Task GeneratedFiles_MeetAllCountsScenariosOverlapCoherenceAndStratificationRules()
    {
        var dir = SubDir("full-checks");
        var summary = await new DatasetGenerator().GenerateAsync(
            new DatasetOptions(TotalExamples: 500, Seed: 42, OutputDirectory: dir),
            ct: CancellationToken.None);

        var train = ExampleFile.Read(summary.TrainFilePath);
        var gold = ExampleFile.Read(summary.GoldFilePath);
        var all = train.Concat(gold).ToList();

        Assert.Equal(500, all.Count);
        Assert.True(all.Count >= 400);
        Assert.True(all.Count(e => e.Label) >= 100);
        Assert.True(all.Count(e => !e.Label) >= 100);
        Assert.All(all, e => Assert.Equal("synthetic", e.Source));
        Assert.All(all, DatasetProfileTests.AssertCoherent);

        // Normaux : aucun scénario ; aucun S7
        Assert.All(all.Where(e => !e.Label), e => Assert.Null(e.Scenario));
        Assert.DoesNotContain(all, e => e.Scenario == "S7");

        // Tous les 13 profils sont présents
        foreach (var profile in DatasetProfileCatalog.AllProfiles)
            Assert.True(summary.CountsByProfile.GetValueOrDefault(profile.Name) > 0, $"Profil manquant : {profile.Name}");

        // Chaque scénario S1..S6 garde >= 15 menaces DANS train.jsonl APRÈS extraction du jeu or
        foreach (var scenario in new[] { "S1", "S2", "S3", "S4", "S5", "S6" })
        {
            var countInTrain = train.Count(e => e.Label && e.Scenario == scenario);
            Assert.True(countInTrain >= 15, $"Scénario {scenario} n'a que {countInTrain} exemples dans train.jsonl (< 15).");
            Assert.Equal(countInTrain, summary.TrainCountsByScenario[scenario]);
        }

        // Normaux difficiles >= 15 % des normaux, dont au moins un avec max_severity >= 2 (Medium)
        var totalNormals = all.Count(e => !e.Label);
        Assert.True((double)summary.HardNormalCount / totalNormals >= 0.15);
        Assert.Contains(all.Where(e => !e.Label), e => FeatureVectorMapper.GetByName(e.Features, "max_severity") >= 2f);

        // Recouvrement [min, max] des deux classes sur chaque caractéristique dans les fichiers générés
        var normals = all.Where(e => !e.Label).ToList();
        var threats = all.Where(e => e.Label).ToList();
        for (var i = 0; i < FeatureSchema.Count; i++)
        {
            var minN = normals.Min(e => e.Features[i]);
            var maxN = normals.Max(e => e.Features[i]);
            var minT = threats.Min(e => e.Features[i]);
            var maxT = threats.Max(e => e.Features[i]);
            Assert.True(minN <= maxT && minT <= maxN, $"Pas de recouvrement pour '{FeatureSchema.Names[i]}'.");
        }

        // Gold ~ 20 % (+/- 2 points), stratifié, >= 30 par classe
        var goldPercent = (double)gold.Count / all.Count;
        Assert.InRange(goldPercent, 0.18, 0.22);
        Assert.True(gold.Count(e => e.Label) >= 30);
        Assert.True(gold.Count(e => !e.Label) >= 30);
        var goldThreatRatio = (double)gold.Count(e => e.Label) / gold.Count;
        Assert.InRange(goldThreatRatio, 0.45, 0.55);

        // Aucun doublon (vecteur, label) dans train + gold
        var distinctPairs = all
            .Select(e => $"{(e.Label ? 1 : 0)}:{string.Join(',', e.Features)}")
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(all.Count, distinctPairs.Count);
    }

    [Fact]
    public void Regeneration_LeavesExistingGoldUnchanged_AndHasZeroLeakageIntoTrain()
    {
        var dir = SubDir("anti-leak");
        var generator = new DatasetGenerator();

        var first = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 42, OutputDirectory: dir));
        var goldHashBefore = SHA256.HashData(File.ReadAllBytes(first.GoldFilePath));

        var second = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 123, OutputDirectory: dir));
        var goldHashAfter = SHA256.HashData(File.ReadAllBytes(second.GoldFilePath));

        Assert.False(second.GoldCreated);
        Assert.Equal(goldHashBefore, goldHashAfter);

        var gold = ExampleFile.Read(second.GoldFilePath);
        var train = ExampleFile.Read(second.TrainFilePath);
        var goldKeys = gold.Select(e => $"{(e.Label ? 1 : 0)}:{string.Join(',', e.Features)}").ToHashSet(StringComparer.Ordinal);

        Assert.All(train, t =>
            Assert.DoesNotContain($"{(t.Label ? 1 : 0)}:{string.Join(',', t.Features)}", goldKeys));
    }

    [Fact]
    public void Regeneration_PreservesNonSyntheticExamplesInTrain_WhileEnforcingAntiLeakage()
    {
        var dir = SubDir("preserve-real");
        var generator = new DatasetGenerator();
        var first = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 42, OutputDirectory: dir));

        var gold = ExampleFile.Read(first.GoldFilePath);
        var existingTrain = ExampleFile.Read(first.TrainFilePath).ToList();

        // Ajout d'un exemple réel ("scenario") distinct de gold et d'un exemple "scenario" doublon de gold
        var uniqueFeatures = new float[FeatureSchema.Count];
        uniqueFeatures[0] = 2f;
        uniqueFeatures[9] = 1f;
        uniqueFeatures[10] = 3f;
        uniqueFeatures[11] = 0.7777f;
        var realScenarioLine = new TrainingExample(uniqueFeatures, Label: true, Source: "scenario", Scenario: "S2");
        var leakedRealLine = gold[0] with { Source = "scenario" };

        existingTrain.Add(realScenarioLine);
        existingTrain.Add(leakedRealLine);
        ExampleFile.Write(first.TrainFilePath, existingTrain);

        var second = generator.Generate(new DatasetOptions(TotalExamples: 500, Seed: 77, OutputDirectory: dir));
        var regeneratedTrain = ExampleFile.Read(second.TrainFilePath);

        Assert.Equal(1, second.PreservedRealCount);
        Assert.Contains(regeneratedTrain, e =>
            e.Source == "scenario" &&
            e.Scenario == "S2" &&
            e.Features.SequenceEqual(uniqueFeatures));

        var goldKeys = gold.Select(e => $"{(e.Label ? 1 : 0)}:{string.Join(',', e.Features)}").ToHashSet(StringComparer.Ordinal);
        Assert.All(regeneratedTrain, e =>
            Assert.DoesNotContain($"{(e.Label ? 1 : 0)}:{string.Join(',', e.Features)}", goldKeys));
    }

    [Theory]
    [InlineData(399, 0.5, 0.2)]  // < 400 total
    [InlineData(500, 0.15, 0.2)] // < 100 menaces
    [InlineData(400, 0.5, 0.1)]  // < 30 par classe dans gold (20 < 30)
    public void InvalidCountsOrGoldSize_ThrowsClearArgumentExceptionWithoutCreatingFiles(
        int total, double threatRatio, double goldFraction)
    {
        var dir = SubDir($"invalid-{total}-{threatRatio}-{goldFraction}");
        var generator = new DatasetGenerator();

        var ex = Assert.Throws<ArgumentException>(() => generator.Generate(new DatasetOptions(
            TotalExamples: total,
            Seed: 42,
            ThreatRatio: threatRatio,
            GoldFraction: goldFraction,
            OutputDirectory: dir)));

        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void OutputDirectory_CreatedWhenMissing_AndInvalidPathThrowsWithNoPartialTempFiles()
    {
        var nestedMissingDir = Path.Combine(_root, "absent", "nested", "data");
        var summary = new DatasetGenerator().Generate(new DatasetOptions(OutputDirectory: nestedMissingDir));
        Assert.True(Directory.Exists(nestedMissingDir));
        Assert.True(File.Exists(summary.TrainFilePath));
        Assert.True(File.Exists(summary.GoldFilePath));

        // Chemin invalide (pointe sur un fichier existant)
        var blockingFile = Path.Combine(_root, "not-a-directory");
        File.WriteAllText(blockingFile, "bloqueur");
        Assert.Throws<IOException>(() =>
            new DatasetGenerator().Generate(new DatasetOptions(OutputDirectory: blockingFile)));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));

        // Chemin invalide (chaîne vide)
        Assert.Throws<ArgumentException>(() =>
            new DatasetGenerator().Generate(new DatasetOptions(OutputDirectory: "   ")));
    }
}
