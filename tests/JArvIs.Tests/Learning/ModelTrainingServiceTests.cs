using JArvIs.Learning;
using static JArvIs.Tests.Learning.LearningTestData;

namespace JArvIs.Tests.Learning;

public class ModelTrainingServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jarvis-trainer-" + Guid.NewGuid());
    private readonly LearningConfig _config = new();
    private readonly IReadOnlyList<TrainingExample> _gold = Synthetic(50, seed: 99);

    public ModelTrainingServiceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ModelRegistry Registry() => new(Path.Combine(_dir, "models"));

    [Fact]
    public void Refuse_un_jeu_trop_petit()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ModelTrainingService().Run(Synthetic(24, seed: 1), _gold, Registry(), _config, DateTimeOffset.UtcNow));
        Assert.Contains("minExamples", ex.Message);
    }

    [Fact]
    public void Refuse_un_jeu_desequilibre()
    {
        var unbalanced = Synthetic(100, seed: 1).Where(e => e.Label).Concat(Synthetic(10, seed: 2).Where(e => !e.Label)).ToList();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new ModelTrainingService().Run(unbalanced, _gold, Registry(), _config, DateTimeOffset.UtcNow));
        Assert.Contains("minPerClass", ex.Message);
    }

    [Fact]
    public void Premier_entrainement_accepte_et_ecrit_modele_mesures_et_historique()
    {
        var registry = Registry();
        var result = new ModelTrainingService().Run(Synthetic(100, seed: 1), _gold, registry, _config, DateTimeOffset.UtcNow);

        Assert.True(result.Accepted);
        Assert.True(File.Exists(registry.VersionModelPath(1)));
        Assert.True(File.Exists(registry.ActiveModelPath));
        Assert.True(File.Exists(registry.ActiveMetricsPath));
        Assert.Single(registry.ReadHistory());
        Assert.Equal(1, registry.ReadActiveReport()!.Version);
    }

    [Fact]
    public void Un_modele_moins_bon_que_l_actif_est_refuse_et_l_ancien_reste()
    {
        var registry = Registry();
        var service = new ModelTrainingService();
        service.Run(Synthetic(100, seed: 1), _gold, registry, _config, DateTimeOffset.UtcNow);

        // Étiquettes tirées au hasard : le modèle n'apprend rien, son AUC tombe vers 0,5.
        var rng = new Random(7);
        var noisy = Synthetic(100, seed: 3).Select(e => e with { Label = rng.Next(2) == 1 }).ToList();
        var second = service.Run(noisy, _gold, registry, _config, DateTimeOffset.UtcNow);

        Assert.False(second.Accepted);
        Assert.Contains("refusé", second.Message);
        Assert.Equal(1, registry.ReadActiveReport()!.Version);
        Assert.Equal(File.ReadAllBytes(registry.VersionModelPath(1)), File.ReadAllBytes(registry.ActiveModelPath));

        var history = registry.ReadHistory();
        Assert.Equal(2, history.Count);
        Assert.False(history[1].Accepted);
    }

    [Fact]
    public void Un_modele_aussi_bon_est_accepte_et_l_historique_gagne_une_ligne()
    {
        var registry = Registry();
        var service = new ModelTrainingService();
        service.Run(Synthetic(100, seed: 1), _gold, registry, _config, DateTimeOffset.UtcNow);
        var second = service.Run(Synthetic(100, seed: 4), _gold, registry, _config, DateTimeOffset.UtcNow);

        Assert.True(second.Accepted);
        Assert.Equal(2, registry.ReadActiveReport()!.Version);
        Assert.Equal(2, registry.ReadHistory().Count);
    }

    [Fact]
    public void Rollback_revient_a_la_version_precedente()
    {
        var registry = Registry();
        var service = new ModelTrainingService();
        service.Run(Synthetic(100, seed: 1), _gold, registry, _config, DateTimeOffset.UtcNow);
        service.Run(Synthetic(100, seed: 4), _gold, registry, _config, DateTimeOffset.UtcNow);

        Assert.Equal(1, registry.Rollback());
        Assert.Equal(1, registry.ReadActiveReport()!.Version);
        Assert.Throws<InvalidOperationException>(() => registry.Rollback());
    }

    [Fact]
    public void Validation_par_scenario_jamais_vu_est_mesuree()
    {
        var train = Synthetic(100, seed: 1)
            .Select((e, i) => e.Label && i < 60 ? e with { Scenario = "S1", Source = "scenario" } : e)
            .ToList();

        var result = new ModelTrainingService().Run(train, _gold, Registry(), _config, DateTimeOffset.UtcNow);

        var s1 = Assert.Single(result.Report.Scenarios);
        Assert.Equal("S1", s1.Scenario);
        Assert.NotNull(s1.Auc);
        Assert.NotNull(s1.Recall);
        Assert.Equal(30, result.Report.RealExamples);
    }

    [Fact]
    public void Configuration_absente_donne_les_valeurs_par_defaut_et_le_fichier_est_lu()
    {
        var missing = LearningConfig.Load(Path.Combine(_dir, "absent.json"));
        Assert.Equal(100, missing.MinExamples);
        Assert.Equal(30, missing.MinPerClass);
        Assert.Equal(0.02, missing.MaxAucDrop, 6);

        var path = Path.Combine(_dir, "learning.json");
        File.WriteAllText(path, "{ \"minExamples\": 50, \"minPerClass\": 10, \"maxAucDrop\": 0.05 }");
        var loaded = LearningConfig.Load(path);
        Assert.Equal(50, loaded.MinExamples);
        Assert.Equal(10, loaded.MinPerClass);
        Assert.Equal(0.05, loaded.MaxAucDrop, 6);
    }
}
