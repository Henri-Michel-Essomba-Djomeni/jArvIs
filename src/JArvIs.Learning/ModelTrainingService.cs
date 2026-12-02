using System.Globalization;

namespace JArvIs.Learning;

/// <summary>
/// Entraînement complet (dossier v1.1, 14.5) : refus d'un jeu trop petit ou déséquilibré, deux algorithmes,
/// validation par scénario jamais vu, écriture des mesures et de l'historique, et remplacement du modèle actif
/// seulement si l'AUC sur le jeu or ne baisse pas de plus de maxAucDrop.
/// </summary>
public sealed class ModelTrainingService
{
    private readonly RiskModelTrainer _trainer = new();

    public TrainingRunResult Run(IReadOnlyList<TrainingExample> train, IReadOnlyList<TrainingExample> gold,
        ModelRegistry registry, LearningConfig config, DateTimeOffset now)
    {
        EnsureEnoughData(train, config);

        var outcome = _trainer.Train(train, gold);
        var scenarios = ValidateUnseenScenarios(train, gold);

        var version = registry.NextVersion();
        _trainer.Save(outcome, registry.VersionModelPath(version));

        var real = train.Count(e => e.Source != "synthetic");
        var report = new TrainingReport(version, now, outcome.Best, outcome.All, scenarios, train.Count - real, real);
        registry.SaveReport(report);

        var active = registry.ReadActiveReport();
        var accepted = active is null || outcome.Best.Auc >= active.Best.Auc - config.MaxAucDrop;

        string message;
        if (accepted)
        {
            registry.Activate(version);
            message = $"Nouveau modèle v{version} accepté (AUC {Format(outcome.Best.Auc)}, {outcome.Best.Algorithm}).";
        }
        else
        {
            message = $"Nouveau modèle refusé : AUC {Format(outcome.Best.Auc)} contre {Format(active!.Best.Auc)} " +
                      $"pour le modèle actif v{active.Version} (baisse maximale permise : {Format(config.MaxAucDrop)}). " +
                      "L'ancien modèle reste actif.";
        }

        registry.AppendHistory(new HistoryEntry(now, version, outcome.Best.Algorithm, train.Count, real,
            outcome.Best.Auc, outcome.Best.FalsePositives, outcome.Best.FalseNegatives, accepted));

        return new TrainingRunResult(report, accepted, message);
    }

    private static void EnsureEnoughData(IReadOnlyList<TrainingExample> train, LearningConfig config)
    {
        if (train.Count < config.MinExamples)
            throw new InvalidOperationException(
                $"Entraînement refusé : {train.Count} exemples, il en faut au moins {config.MinExamples} (minExamples).");

        var threats = train.Count(e => e.Label);
        var normals = train.Count - threats;
        if (threats < config.MinPerClass || normals < config.MinPerClass)
            throw new InvalidOperationException(
                $"Entraînement refusé : jeu déséquilibré ({threats} menaces, {normals} normaux), " +
                $"il faut au moins {config.MinPerClass} exemples par classe (minPerClass).");
    }

    // Pour chaque scénario : entraîner sans lui, tester sur lui (plus les exemples normaux du jeu or,
    // sinon l'AUC n'est pas définie). C'est la mesure la plus honnête de la généralisation.
    private IReadOnlyList<ScenarioResult> ValidateUnseenScenarios(
        IReadOnlyList<TrainingExample> train, IReadOnlyList<TrainingExample> gold)
    {
        var results = new List<ScenarioResult>();
        var names = train.Select(e => e.Scenario).Where(s => !string.IsNullOrEmpty(s))
            .Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();

        foreach (var name in names)
        {
            var held = train.Where(e => e.Scenario == name).ToList();
            var rest = train.Where(e => e.Scenario != name).ToList();
            var test = held.Concat(gold.Where(e => !e.Label)).ToList();
            try
            {
                var best = _trainer.Train(rest, test).Best;
                results.Add(new ScenarioResult(name!, held.Count, best.Auc, best.Recall, null));
            }
            catch (InvalidOperationException ex)
            {
                results.Add(new ScenarioResult(name!, held.Count, null, null, ex.Message));
            }
        }
        return results;
    }

    private static string Format(double value) => value.ToString("F3", CultureInfo.InvariantCulture);
}
