using Microsoft.ML;

namespace JArvIs.Learning;

public sealed record TrainingOutcome(
    ITransformer Model, DataViewSchema InputSchema, ModelMetrics Best, IReadOnlyList<ModelMetrics> All);

/// <summary>
/// Entraîne deux algorithmes (régression logistique et arbres), mesure l'AUC sur le jeu « or » et retient le meilleur
/// (dossier v1.1, 14.5.1). Les garde-fous (taille minimale, refus d'un modèle moins bon, historique) sont ceux de T30.
/// </summary>
public sealed class RiskModelTrainer
{
    public const string LogisticRegression = "LbfgsLogisticRegression";
    public const string FastTree = "FastTree";

    private readonly MLContext _ml = new(seed: 42);

    public TrainingOutcome Train(IReadOnlyList<TrainingExample> train, IReadOnlyList<TrainingExample> gold)
    {
        RequireBothClasses(train, "jeu d'entraînement");
        RequireBothClasses(gold, "jeu or");

        var trainData = ToDataView(train);
        var goldData = ToDataView(gold);

        var candidates = new (string Name, IEstimator<ITransformer> Pipeline)[]
        {
            (LogisticRegression, Normalize().Append(_ml.BinaryClassification.Trainers.LbfgsLogisticRegression())),
            (FastTree, Normalize()
                .Append(_ml.BinaryClassification.Trainers.FastTree(numberOfLeaves: 8, numberOfTrees: 50, minimumExampleCountPerLeaf: 5))
                .Append(_ml.BinaryClassification.Calibrators.Platt())),
        };

        TrainingOutcome? best = null;
        var all = new List<ModelMetrics>();
        foreach (var (name, pipeline) in candidates)
        {
            var model = pipeline.Fit(trainData);
            var metrics = Evaluate(name, model, goldData, train.Count, gold.Count);
            all.Add(metrics);

            // En cas d'égalité, on garde le premier (la régression logistique, plus simple à expliquer).
            if (best is null || metrics.Auc > best.Best.Auc)
                best = new TrainingOutcome(model, trainData.Schema, metrics, all);
        }

        return best! with { All = all };
    }

    public void Save(TrainingOutcome outcome, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _ml.Model.Save(outcome.Model, outcome.InputSchema, path);
    }

    /// <summary>Mesure un modèle déjà enregistré sur un jeu (commande evaluate). Même jeu or, mêmes chiffres.</summary>
    public ModelMetrics EvaluateModel(string modelPath, IReadOnlyList<TrainingExample> gold)
    {
        RequireBothClasses(gold, "jeu or");
        var model = _ml.Model.Load(modelPath, out _);
        return Evaluate("modèle enregistré", model, ToDataView(gold), 0, gold.Count);
    }

    /// <summary>Découpe stratifiée (même proportion de chaque classe), déterministe pour une graine donnée.</summary>
    public static (IReadOnlyList<TrainingExample> Train, IReadOnlyList<TrainingExample> Test) StratifiedSplit(
        IReadOnlyList<TrainingExample> examples, double testFraction = 0.2, int seed = 42)
    {
        var rng = new Random(seed);
        var train = new List<TrainingExample>();
        var test = new List<TrainingExample>();

        foreach (var group in new[] { examples.Where(e => e.Label).ToList(), examples.Where(e => !e.Label).ToList() })
        {
            var shuffled = group.OrderBy(_ => rng.Next()).ToList();
            var testCount = (int)Math.Round(shuffled.Count * testFraction);
            test.AddRange(shuffled.Take(testCount));
            train.AddRange(shuffled.Skip(testCount));
        }
        return (train, test);
    }

    private IEstimator<ITransformer> Normalize() => _ml.Transforms.NormalizeMinMax("Features");

    private IDataView ToDataView(IReadOnlyList<TrainingExample> examples) =>
        _ml.Data.LoadFromEnumerable(examples.Select(e =>
            new ModelInput { Features = e.Features.ToArray(), Label = e.Label }));

    private ModelMetrics Evaluate(string name, ITransformer model, IDataView gold, int trainCount, int goldCount)
    {
        var scored = model.Transform(gold);
        var auc = _ml.BinaryClassification.Evaluate(scored, labelColumnName: "Label").AreaUnderRocCurve;

        var rows = _ml.Data.CreateEnumerable<ScoredRow>(scored, reuseRowObject: false).ToList();
        int tp = rows.Count(r => r.Label && r.PredictedLabel);
        int fp = rows.Count(r => !r.Label && r.PredictedLabel);
        int tn = rows.Count(r => !r.Label && !r.PredictedLabel);
        int fn = rows.Count(r => r.Label && !r.PredictedLabel);

        double Ratio(int a, int b) => b == 0 ? 0 : (double)a / b;
        return new ModelMetrics(name, Ratio(tp + tn, rows.Count), Ratio(tp, tp + fp), Ratio(tp, tp + fn), auc,
            tp, fp, tn, fn, trainCount, goldCount);
    }

    private static void RequireBothClasses(IReadOnlyList<TrainingExample> examples, string what)
    {
        if (!examples.Any(e => e.Label) || !examples.Any(e => !e.Label))
            throw new InvalidOperationException($"Le {what} doit contenir des exemples des deux classes (menace et normal).");
    }

    public sealed class ScoredRow
    {
        public bool Label { get; set; }
        public bool PredictedLabel { get; set; }
    }
}
