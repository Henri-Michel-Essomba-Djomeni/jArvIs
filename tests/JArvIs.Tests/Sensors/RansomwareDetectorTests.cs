using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Sensors.D06;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class RansomwareDetectorTests
{
    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan t) => _now += t;
    }

    private sealed class FakePublisher : IEventPublisher
    {
        public List<SecurityEvent> Published { get; } = new();
        public ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct)
        {
            Published.Add(securityEvent);
            return ValueTask.CompletedTask;
        }
    }

    private static (RansomwareDetector Detector, FakePublisher Publisher, ManualTime Time) Make(double? entropy)
    {
        var time = new ManualTime();
        var pub = new FakePublisher();
        var det = new RansomwareDetector(NullLogger<RansomwareDetector>.Instance, pub, time, _ => entropy);
        return (det, pub, time);
    }

    private static SecurityEvent File(string kind, string path, string? oldPath = null)
    {
        var data = new Dictionary<string, string> { ["Path"] = path, ["Extension"] = Path.GetExtension(path) };
        if (oldPath is not null) data["OldPath"] = oldPath;
        return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.File", kind, null, path, null, data);
    }

    private static string Dir(int i, int folders) => $@"C:\jarvis-lab\d{i % folders}";
    private static SecurityEvent Mod(int i, int folders = 3) => File("FileModified", $@"{Dir(i, folders)}\doc{i:000}.txt");
    private static SecurityEvent Ren(int i, string ext = ".locked", int folders = 3) =>
        File("FileRenamed", $@"{Dir(i, folders)}\doc{i:000}{ext}", $@"{Dir(i, folders)}\doc{i:000}.txt");
    private static SecurityEvent Created(int i) => File("FileCreated", $@"C:\jarvis-lab\d{i % 3}\new{i:000}.txt");

    private static async Task Feed(RansomwareDetector d, IEnumerable<SecurityEvent> events)
    {
        foreach (var e in events) await d.AnalyzeAsync(e, CancellationToken.None);
    }

    private static async Task<Finding> StageTwo(RansomwareDetector d, SecurityEvent alert) =>
        Assert.Single(await d.AnalyzeAsync(alert, CancellationToken.None));

    [Fact]
    public async Task Vingt_neuf_evenements_pas_d_alerte()
    {
        var (d, p, _) = Make(7.9);
        await Feed(d, Enumerable.Range(0, 29).Select(i => Mod(i)));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Trente_evenements_sans_entropie_ni_extension_pas_d_alerte()
    {
        var (d, p, _) = Make(3.0);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Mod(i)));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Trente_evenements_dans_deux_dossiers_seulement_pas_d_alerte()
    {
        var (d, p, _) = Make(7.9);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Mod(i, folders: 2)));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Trente_evenements_avec_entropie_alerte_confiance_0_8()
    {
        var (d, p, _) = Make(7.9);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Mod(i)));

        var alert = Assert.Single(p.Published);
        Assert.Equal("D06.Ransomware", alert.Source);
        Assert.Equal("MassFileActivity", alert.Kind);
        Assert.Equal("30", alert.Data["FileCount"]);
        Assert.Equal("10", alert.Data["WindowSeconds"]);
        Assert.Equal("3", alert.Data["DistinctFolders"]);
        Assert.Equal("1.00", alert.Data["EntropyRatio"]);
        Assert.Equal("", alert.Data["NewExtension"]);

        var f = await StageTwo(d, alert);
        Assert.Equal("D06-MASS-MODIFY", f.RuleId);
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Equal(0.8, f.Confidence, 6);
    }

    [Fact]
    public async Task Entropie_et_extension_reunies_confiance_1_0()
    {
        var (d, p, _) = Make(7.9);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Ren(i)));

        var alert = Assert.Single(p.Published);
        Assert.Equal(".locked", alert.Data["NewExtension"]);
        Assert.Equal(1.0, (await StageTwo(d, alert)).Confidence, 6);
    }

    [Fact]
    public async Task Extension_seule_suffit_confiance_0_8()
    {
        var (d, p, _) = Make(3.0);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Ren(i)));

        var alert = Assert.Single(p.Published);
        Assert.Equal(".locked", alert.Data["NewExtension"]);
        Assert.Equal(0.8, (await StageTwo(d, alert)).Confidence, 6);
    }

    [Fact]
    public async Task Renommages_vers_des_extensions_variees_ne_donnent_pas_la_condition_extension()
    {
        var (d, p, _) = Make(3.0);
        string[] exts = { ".a", ".b", ".c", ".d", ".e" };
        await Feed(d, Enumerable.Range(0, 30).Select(i => Ren(i, exts[i % 5])));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Fichiers_illisibles_ignores_pas_d_alerte()
    {
        var (d, p, _) = Make(null);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Mod(i)));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Evenements_espaces_de_plus_de_dix_secondes_pas_d_alerte()
    {
        var (d, p, t) = Make(7.9);
        for (int i = 0; i < 30; i++)
        {
            await d.AnalyzeAsync(Mod(i), CancellationToken.None);
            t.Advance(TimeSpan.FromSeconds(2));   // 5 événements seulement par fenêtre de 10 s
        }
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Deux_cents_FileCreated_pas_d_alerte()
    {
        var (d, p, _) = Make(7.9);
        Assert.False(d.Handles(Created(0)));
        await Feed(d, Enumerable.Range(0, 200).Select(Created));
        Assert.Empty(p.Published);
    }

    [Fact]
    public async Task Repos_de_30_secondes_entre_deux_alertes()
    {
        var (d, p, t) = Make(7.9);
        await Feed(d, Enumerable.Range(0, 30).Select(i => Mod(i)));
        Assert.Single(p.Published);

        await Feed(d, Enumerable.Range(30, 30).Select(i => Mod(i)));   // même instant : repos
        Assert.Single(p.Published);

        t.Advance(TimeSpan.FromSeconds(31));
        await Feed(d, Enumerable.Range(100, 30).Select(i => Mod(i)));
        Assert.Equal(2, p.Published.Count);
    }

    [Fact]
    public async Task Un_fichier_renomme_est_echantillonne_sous_son_nouveau_nom()
    {
        var asked = new List<string>();
        var time = new ManualTime();
        var pub = new FakePublisher();
        var d = new RansomwareDetector(NullLogger<RansomwareDetector>.Instance, pub, time,
            path => { asked.Add(path); return 7.9; });

        // 15 fichiers modifiés puis renommés + 15 renommés seulement
        await Feed(d, Enumerable.Range(0, 15).Select(i => Mod(i)));
        await Feed(d, Enumerable.Range(0, 30).Select(i => Ren(i)));

        Assert.NotEmpty(asked);
        Assert.All(asked, a => Assert.EndsWith(".locked", a));
    }

    [Fact]
    public void Handles_les_bons_evenements()
    {
        var (d, _, _) = Make(7.9);
        Assert.True(d.Handles(Mod(0)));
        Assert.True(d.Handles(Ren(0)));
        Assert.False(d.Handles(Created(0)));
        Assert.False(d.Handles(File("FileDeleted", @"C:\a.txt")));
        var mass = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D06.Ransomware", "MassFileActivity",
            null, null, null, new Dictionary<string, string>());
        Assert.True(d.Handles(mass));
    }

    [Fact]
    public async Task Etape_2_sans_condition_forte_confiance_0_6()
    {
        var (d, _, _) = Make(7.9);
        var mass = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D06.Ransomware", "MassFileActivity",
            null, null, null, new Dictionary<string, string> { ["EntropyRatio"] = "0.30", ["NewExtension"] = "" });
        Assert.Equal(0.6, (await StageTwo(d, mass)).Confidence, 6);
    }
}

public class EntropySamplerTests
{
    [Fact]
    public void Octets_identiques_entropie_nulle() =>
        Assert.Equal(0, EntropySampler.Compute(new byte[1000]), 6);

    [Fact]
    public void Tous_les_octets_une_fois_entropie_8()
    {
        var data = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        Assert.Equal(8.0, EntropySampler.Compute(data), 6);
    }

    [Fact]
    public void Fichier_aleatoire_depasse_le_seuil_et_texte_reste_dessous()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jarvis-entropy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string random = Path.Combine(dir, "random.bin");
            File.WriteAllBytes(random, System.Security.Cryptography.RandomNumberGenerator.GetBytes(16384));
            string text = Path.Combine(dir, "text.txt");
            File.WriteAllText(text, string.Concat(Enumerable.Repeat("Bonjour, ceci est un texte ordinaire. ", 400)));

            Assert.True(EntropySampler.Sample(random) >= 7.5);
            Assert.True(EntropySampler.Sample(text) < 6.0);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Fichier_absent_donne_null() =>
        Assert.Null(EntropySampler.Sample(@"C:\jarvis-lab\n-existe-pas-" + Guid.NewGuid().ToString("N") + ".bin"));
}
