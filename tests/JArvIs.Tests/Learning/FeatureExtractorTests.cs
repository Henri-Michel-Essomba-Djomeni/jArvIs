using JArvIs.Core.Models;
using JArvIs.Learning;
using static JArvIs.Tests.Learning.LearningTestData;

namespace JArvIs.Tests.Learning;

public class FeatureExtractorTests
{
    [Fact]
    public void Le_schema_declare_autant_de_noms_que_de_caracteristiques()
    {
        Assert.Equal(FeatureSchema.Count, FeatureSchema.Names.Count);
        Assert.Equal(FeatureSchema.Count, FeatureExtractor.Extract(Array.Empty<Finding>()).Length);
    }

    [Fact]
    public void Memes_findings_meme_vecteur()
    {
        var findings = new[] { F("D01-YARA-EICAR", Severity.Critical, 0.95), F("D02-PROC-X", Severity.Low, 0.4) };
        Assert.Equal(FeatureExtractor.Extract(findings), FeatureExtractor.Extract(findings));
    }

    [Fact]
    public void Aucun_finding_donne_un_vecteur_nul()
    {
        Assert.All(FeatureExtractor.Extract(Array.Empty<Finding>()), x => Assert.Equal(0f, x));
    }

    [Fact]
    public void Compte_par_module_gravite_et_confiance_maximales()
    {
        var v = FeatureExtractor.Extract(new[]
        {
            F("D01-A", Severity.High, 0.6), F("D01-B", Severity.Critical, 0.95), F("D06-MASS-MODIFY", Severity.Medium, 0.7),
        });

        Assert.Equal(2f, v[0]);    // D01
        Assert.Equal(1f, v[5]);    // D06
        Assert.Equal(2f, v[9]);    // modules distincts
        Assert.Equal(4f, v[10]);   // Critical
        Assert.Equal(0.95f, v[11], 3);
    }

    [Fact]
    public void Detecte_les_drapeaux_de_regles()
    {
        var v = FeatureExtractor.Extract(new[]
        {
            F("D01-HEUR-FROM-INTERNET"), F("D01-HEUR-UNSIGNED"), F("D09-REP-BAD-IP"), F("D01-TRUST-MS-SIGNED"),
        });

        Assert.Equal(1f, v[12]);
        Assert.Equal(1f, v[13]);
        Assert.Equal(1f, v[14]);
        Assert.Equal(1f, v[15]);
    }

    [Fact]
    public void Un_finding_D03_leve_le_drapeau_reseau()
    {
        Assert.Equal(1f, FeatureExtractor.Extract(new[] { F("D03-NET-SUSPECT") })[14]);
    }

    [Fact]
    public void Fichiers_par_minute_et_usb_de_confiance_viennent_des_evenements()
    {
        var t0 = DateTimeOffset.UtcNow;
        var events = Enumerable.Range(0, 120).Select(i => Ev("FileModified", t0.AddMilliseconds(i * 100))).ToList();
        events.Add(Ev("DeviceConnected", t0, "D07.Usb", new Dictionary<string, string> { ["Trusted"] = "true" }));

        var v = FeatureExtractor.Extract(new[] { F("D06-MASS-MODIFY") }, events);

        Assert.Equal(120f, v[16], 1);   // 120 fichiers en 12 s, durée comptée pour 1 minute
        Assert.Equal(1f, v[17]);
    }

    [Fact]
    public void Sans_evenements_les_caracteristiques_d_evenements_valent_zero()
    {
        var v = FeatureExtractor.Extract(new[] { F("D06-MASS-MODIFY") });
        Assert.Equal(0f, v[16]);
        Assert.Equal(0f, v[17]);
    }
}
