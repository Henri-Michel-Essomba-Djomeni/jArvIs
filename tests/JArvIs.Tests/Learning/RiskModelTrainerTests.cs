using JArvIs.Core.Models;
using JArvIs.Learning;
using static JArvIs.Tests.Learning.LearningTestData;

namespace JArvIs.Tests.Learning;

public class RiskModelTrainerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jarvis-learning-" + Guid.NewGuid());

    public RiskModelTrainerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Entraine_les_deux_algorithmes_et_retient_le_meilleur_AUC()
    {
        var (train, gold) = RiskModelTrainer.StratifiedSplit(Synthetic(100, seed: 1));
        var outcome = new RiskModelTrainer().Train(train, gold);

        Assert.Equal(2, outcome.All.Count);
        Assert.Contains(outcome.All, m => m.Algorithm == RiskModelTrainer.LogisticRegression);
        Assert.Contains(outcome.All, m => m.Algorithm == RiskModelTrainer.FastTree);
        Assert.Equal(outcome.All.Max(m => m.Auc), outcome.Best.Auc);
        Assert.True(outcome.Best.Auc > 0.9, $"AUC trop bas : {outcome.Best.Auc}");
        Assert.Equal(gold.Count, outcome.Best.TruePositives + outcome.Best.FalsePositives
            + outcome.Best.TrueNegatives + outcome.Best.FalseNegatives);
    }

    [Fact]
    public void Le_modele_sauvegarde_puis_charge_ajuste_dans_le_bon_sens()
    {
        var (train, gold) = RiskModelTrainer.StratifiedSplit(Synthetic(100, seed: 2));
        var trainer = new RiskModelTrainer();
        var path = Path.Combine(_dir, "models", "risk.zip");
        trainer.Save(trainer.Train(train, gold), path);

        var adjuster = new MlScoreAdjuster(path);
        Assert.True(adjuster.HasModel);

        var threat = new[]
        {
            F("D01-YARA-EICAR", Severity.Critical, 0.95), F("D01-HEUR-UNSIGNED", Severity.Medium, 0.9),
            F("D02-PROC-X", Severity.High, 0.9),
        };
        var benign = new[] { F("D01-TRUST-MS-SIGNED", Severity.Info, 0.2) };

        var up = adjuster.Adjust(Inc(), threat, 60);
        var down = adjuster.Adjust(Inc(), benign, 60);

        Assert.InRange(up, 1, 15);
        Assert.InRange(down, -15, -1);
    }

    [Fact]
    public void Entrainement_deterministe_pour_la_meme_graine()
    {
        var (train, gold) = RiskModelTrainer.StratifiedSplit(Synthetic(80, seed: 3));
        var a = new RiskModelTrainer().Train(train, gold).Best;
        var b = new RiskModelTrainer().Train(train, gold).Best;
        Assert.Equal(a.Auc, b.Auc, 3);
        Assert.Equal(a.Algorithm, b.Algorithm);
    }

    [Fact]
    public void Un_jeu_sans_une_des_deux_classes_est_refuse_avec_un_message_clair()
    {
        var onlyThreats = Synthetic(20, seed: 4).Where(e => e.Label).ToList();
        var gold = Synthetic(10, seed: 5);
        var ex = Assert.Throws<InvalidOperationException>(() => new RiskModelTrainer().Train(onlyThreats, gold));
        Assert.Contains("deux classes", ex.Message);
    }

    [Fact]
    public void Decoupe_stratifiee_garde_les_proportions_et_ne_perd_rien()
    {
        var all = Synthetic(50, seed: 6);
        var (train, test) = RiskModelTrainer.StratifiedSplit(all);

        Assert.Equal(all.Count, train.Count + test.Count);
        Assert.Equal(20, test.Count);
        Assert.Equal(10, test.Count(e => e.Label));
    }

    [Fact]
    public void Fichier_jsonl_ecrit_puis_relu_donne_les_memes_exemples()
    {
        var path = Path.Combine(_dir, "data", "train.jsonl");
        var examples = Synthetic(5, seed: 7);
        ExampleFile.Write(path, examples);

        var back = ExampleFile.Read(path);

        Assert.Equal(examples.Count, back.Count);
        Assert.Equal(examples[0].Features, back[0].Features);
        Assert.Equal(examples[0].Label, back[0].Label);
    }

    [Fact]
    public void Fichier_jsonl_avec_un_mauvais_nombre_de_caracteristiques_est_refuse()
    {
        var path = Path.Combine(_dir, "bad.jsonl");
        File.WriteAllText(path, "{\"features\":[1,2,3],\"label\":1}\n");
        var ex = Assert.Throws<InvalidDataException>(() => ExampleFile.Read(path));
        Assert.Contains("schéma", ex.Message);
    }
}
