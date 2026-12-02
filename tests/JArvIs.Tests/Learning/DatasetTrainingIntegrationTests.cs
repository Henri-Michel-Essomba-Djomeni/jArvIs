using System.Globalization;
using JArvIs.Learning;
using JArvIs.Learning.Dataset;
using Xunit.Abstractions;

namespace JArvIs.Tests.Learning;

public sealed class DatasetTrainingIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-train-int-" + Guid.NewGuid());
    private readonly ITestOutputHelper _output;

    public DatasetTrainingIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void GeneratedDataset_TrainsCleanlyWithModelTrainingService_AndHasNonTrivialAucBelow0995()
    {
        var dataDir = Path.Combine(_root, "data");
        var modelsDir = Path.Combine(_root, "models");

        var summary = new DatasetGenerator().Generate(new DatasetOptions(
            TotalExamples: 500,
            Seed: 42,
            OutputDirectory: dataDir));

        var train = ExampleFile.Read(summary.TrainFilePath);
        var gold = ExampleFile.Read(summary.GoldFilePath);
        var registry = new ModelRegistry(modelsDir);
        var config = new LearningConfig();

        var result = new ModelTrainingService().Run(train, gold, registry, config, DateTimeOffset.UtcNow);

        var bestAuc = result.Report.Best.Auc;
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Meilleur algorithme : {result.Report.Best.Algorithm}, AUC = {bestAuc:F4}"));

        foreach (var alg in result.Report.Algorithms)
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {alg.Algorithm} : AUC = {alg.Auc:F4}"));

        foreach (var s in result.Report.Scenarios)
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  Scénario {s.Scenario} ({s.Examples} ex.) : AUC = {s.Auc:F4}, rappel = {s.Recall:F4} ({s.Remark ?? "OK"})"));

        Assert.True(result.Accepted);
        Assert.True(bestAuc > 0.70, $"AUC trop faible ({bestAuc:F4}), les profils ne sont pas suffisamment informatifs.");
        Assert.True(bestAuc < 0.995, $"AUC trop élevée ({bestAuc:F4} >= 0.995) : jeu trop trivial, augmenter le recouvrement.");
        Assert.Equal(6, result.Report.Scenarios.Count);
        Assert.All(result.Report.Scenarios, s => Assert.NotNull(s.Auc));
    }
}
