using JArvIs.Core.Models;
using JArvIs.Learning;
using static JArvIs.Tests.Learning.LearningTestData;

namespace JArvIs.Tests.Learning;

public class ScoreAdjusterTests
{
    [Fact]
    public void NullScoreAdjuster_renvoie_zero()
    {
        Assert.Equal(0, new NullScoreAdjuster().Adjust(Inc(), new[] { F("D01-X") }, 60));
    }

    [Fact]
    public void MlScoreAdjuster_sans_fichier_modele_renvoie_zero()
    {
        var adjuster = new MlScoreAdjuster(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip"));
        Assert.False(adjuster.HasModel);
        Assert.Equal(0, adjuster.Adjust(Inc(), new[] { F("D01-X", Severity.Critical, 0.99) }, 60));
    }

    [Fact]
    public void MlScoreAdjuster_avec_fichier_illisible_renvoie_zero()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");
        File.WriteAllText(path, "ceci n'est pas un modèle");
        try
        {
            var adjuster = new MlScoreAdjuster(path);
            Assert.False(adjuster.HasModel);
            Assert.Equal(0, adjuster.Adjust(Inc(), new[] { F("D01-X") }, 60));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0.0, -15)]
    [InlineData(0.5, 0)]
    [InlineData(1.0, 15)]
    [InlineData(0.7, 6)]
    [InlineData(0.3, -6)]
    public void Ajustement_suit_la_formule_du_dossier(double p, int expected)
    {
        Assert.Equal(expected, MlScoreAdjuster.ToAdjustment(p));
    }

    [Theory]
    [InlineData(-5.0)]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(42.0)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void Ajustement_reste_entre_moins_15_et_plus_15_quelle_que_soit_la_probabilite(double p)
    {
        var adjustment = MlScoreAdjuster.ToAdjustment(p);
        Assert.InRange(adjustment, -15, 15);
    }

    [Fact]
    public void Balayage_de_0_a_1_reste_dans_les_bornes()
    {
        for (var i = 0; i <= 1000; i++)
            Assert.InRange(MlScoreAdjuster.ToAdjustment(i / 1000.0), -15, 15);
    }
}
