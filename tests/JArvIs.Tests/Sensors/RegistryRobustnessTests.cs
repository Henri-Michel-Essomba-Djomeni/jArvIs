using JArvIs.Sensors.D02.Registry;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class RegistryRobustnessTests
{
    private const string Sid1 = "S-1-5-21-1";
    private const string Sid2 = "S-1-5-21-2";

    private static string RunKey(string sid) => $@"HKU\{sid}\Software\Microsoft\Windows\CurrentVersion\Run";

    private static Dictionary<RegistryValueId, string> Snap(params (string key, string name, string value)[] values) =>
        values.ToDictionary(v => new RegistryValueId(v.key, v.name), v => v.value);

    [Fact]
    public void Releve_incomplet_les_valeurs_manquantes_ne_reviennent_pas_comme_ajoutees()
    {
        var previous = Snap((RunKey(Sid1), "A", "a.exe"), (RunKey(Sid1), "B", "b.exe"));
        var incomplete = Snap((RunKey(Sid1), "A", "a.exe"));   // B était illisible ce tour-là

        var merged = RegistryDiff.Merge(previous, incomplete);

        Assert.Equal(2, merged.Count);
        // au tour suivant B revient : ce n'est pas une nouvelle valeur
        Assert.Empty(RegistryDiff.Compute(merged, previous));
    }

    [Fact]
    public void Merge_prend_la_valeur_la_plus_recente()
    {
        var previous = Snap((RunKey(Sid1), "A", "ancien.exe"));
        var current = Snap((RunKey(Sid1), "A", "nouveau.exe"));
        var merged = RegistryDiff.Merge(previous, current);
        Assert.Equal("nouveau.exe", merged[new RegistryValueId(RunKey(Sid1), "A")]);
    }

    [Fact]
    public void Profil_qui_vient_de_se_charger_ses_valeurs_sont_la_reference()
    {
        var changes = new List<RegistryValueChange>
        {
            new(RunKey(Sid1), "Teams", null, "t.exe"),      // profil déjà connu : vrai ajout
            new(RunKey(Sid2), "OneDrive", null, "o.exe"),   // profil qui vient de se charger
        };

        var kept = RegistryDiff.IgnoreNewProfiles(changes,
            new HashSet<string> { Sid1 }, new HashSet<string> { Sid1, Sid2 });

        var c = Assert.Single(kept);
        Assert.Equal("Teams", c.ValueName);
    }

    [Fact]
    public void Sans_nouveau_profil_rien_n_est_retire()
    {
        var changes = new List<RegistryValueChange> { new(RunKey(Sid1), "Teams", null, "t.exe") };
        var kept = RegistryDiff.IgnoreNewProfiles(changes,
            new HashSet<string> { Sid1 }, new HashSet<string> { Sid1 });
        Assert.Single(kept);
    }

    [Fact]
    public void Identifiant_de_profil_voisin_n_est_pas_confondu()
    {
        // S-1-5-21-1 (déjà connu) ne doit pas être masqué par le nouveau S-1-5-21-10
        var changes = new List<RegistryValueChange> { new(RunKey("S-1-5-21-1"), "X", null, "x.exe") };
        var kept = RegistryDiff.IgnoreNewProfiles(changes,
            new HashSet<string> { "S-1-5-21-1" }, new HashSet<string> { "S-1-5-21-1", "S-1-5-21-10" });
        Assert.Single(kept);
    }
}
