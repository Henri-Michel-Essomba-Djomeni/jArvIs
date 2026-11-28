using System.Net;
using JArvIs.Core.Models;
using JArvIs.Sensors.D03;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class NetworkTests
{
    // ---------- IpClassifier ----------

    [Theory]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.10.10", false)]
    [InlineData("224.0.0.251", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("172.15.255.255", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("203.0.113.50", true)]   // adresse de documentation : publique pour jArvIs
    public void IpClassifier_distingue_prive_et_public(string ip, bool expected) =>
        Assert.Equal(expected, IpClassifier.IsPublic(IPAddress.Parse(ip)));

    [Fact]
    public void IpClassifier_texte_invalide_n_est_pas_public() =>
        Assert.False(IpClassifier.IsPublic("pas une adresse"));

    // ---------- conversion des ports ----------

    [Theory]
    [InlineData(0x5000u, 80)]
    [InlineData(0xBB01u, 443)]
    public void Ports_en_ordre_reseau_sont_inverses(uint raw, int expected) =>
        Assert.Equal(expected, TcpTable.ToPort(raw));

    // ---------- comparaison de deux tours ----------

    private static TcpConnection Tcp(int state, string local, int lport, string remote, int rport, int pid = 100) =>
        new(pid, state, IPAddress.Parse(local), lport, IPAddress.Parse(remote), rport);

    [Fact]
    public void Premier_tour_sans_evenement()
    {
        var changes = NetworkDiff.Compute(null, new[] { Tcp(TcpTable.Established, "10.0.0.5", 50000, "203.0.113.50", 4444) });
        Assert.Empty(changes.NewConnections);
        Assert.Empty(changes.NewListeners);
    }

    [Fact]
    public void Connexion_ajoutee_donne_un_seul_evenement()
    {
        var old = Tcp(TcpTable.Established, "10.0.0.5", 50000, "8.8.8.8", 443);
        var added = Tcp(TcpTable.Established, "10.0.0.5", 50001, "203.0.113.50", 4444);

        var changes = NetworkDiff.Compute(new HashSet<TcpConnection> { old }, new[] { old, added });

        Assert.Equal(added, Assert.Single(changes.NewConnections));
        Assert.Empty(changes.NewListeners);
    }

    [Fact]
    public void Connexion_disparue_ne_donne_rien()
    {
        var old = Tcp(TcpTable.Established, "10.0.0.5", 50000, "8.8.8.8", 443);
        var changes = NetworkDiff.Compute(new HashSet<TcpConnection> { old }, Array.Empty<TcpConnection>());
        Assert.Empty(changes.NewConnections);
        Assert.Empty(changes.NewListeners);
    }

    [Fact]
    public void Nouveau_port_en_ecoute_donne_PortListening()
    {
        var listen = Tcp(TcpTable.Listen, "0.0.0.0", 4444, "0.0.0.0", 0);
        var changes = NetworkDiff.Compute(new HashSet<TcpConnection>(), new[] { listen });
        Assert.Equal(listen, Assert.Single(changes.NewListeners));
        Assert.Empty(changes.NewConnections);
    }

    [Fact]
    public void Autres_etats_sont_ignores()
    {
        var closing = Tcp(8, "10.0.0.5", 50000, "8.8.8.8", 443);   // CLOSE_WAIT
        var changes = NetworkDiff.Compute(new HashSet<TcpConnection>(), new[] { closing });
        Assert.Empty(changes.NewConnections);
        Assert.Empty(changes.NewListeners);
    }

    // ---------- baseline ----------

    [Fact]
    public void Baseline_enregistree_puis_relue()
    {
        string path = Path.Combine(Path.GetTempPath(), "jarvis-baseline-" + Guid.NewGuid().ToString("N"), "baseline-ports.json");
        try
        {
            var store = new BaselineStore(path);
            Assert.False(store.Exists);
            store.Save(new[] { 443, 80, 80 });

            var reread = new BaselineStore(path);
            Assert.True(reread.Contains(80));
            Assert.True(reread.Contains(443));
            Assert.False(reread.Contains(4444));
        }
        finally
        {
            string? dir = Path.GetDirectoryName(path);
            if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Baseline_absente_ne_declare_rien_de_nouveau() =>
        Assert.True(new BaselineStore(Path.Combine(Path.GetTempPath(), "inexistant-" + Guid.NewGuid().ToString("N") + ".json")).Contains(4444));

    // ---------- détecteur ----------

    private sealed class FakeBaseline : IBaselinePorts
    {
        private readonly HashSet<int> _ports;
        public FakeBaseline(params int[] ports) => _ports = new HashSet<int>(ports);
        public bool Contains(int port) => _ports.Contains(port);
    }

    private static NetworkDetector Detector(params int[] baseline) =>
        new(NullLogger<NetworkDetector>.Instance, new FakeBaseline(baseline));

    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string Downloads = @"C:\Users\bob\Downloads\setup-helper.exe";
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static SecurityEvent Listening(string address, int port, string? image)
    {
        var data = new Dictionary<string, string>
        {
            ["ProcessId"] = "100", ["LocalAddress"] = address, ["LocalPort"] = port.ToString(),
        };
        if (image is not null) data["ImagePath"] = image;
        return new SecurityEvent(Guid.NewGuid(), T0, "D03.Network", "PortListening", 100, image, null, data);
    }

    private static SecurityEvent Connection(string remote, int port, string? image, int pid = 100, DateTimeOffset? at = null)
    {
        var data = new Dictionary<string, string>
        {
            ["ProcessId"] = pid.ToString(), ["LocalAddress"] = "10.0.0.5", ["LocalPort"] = "50000",
            ["RemoteAddress"] = remote, ["RemotePort"] = port.ToString(),
        };
        if (image is not null) data["ImagePath"] = image;
        return new SecurityEvent(Guid.NewGuid(), at ?? T0, "D03.Network", "ConnectionOpened", pid, image, null, data);
    }

    private static async Task<IReadOnlyList<Finding>> Run(NetworkDetector d, SecurityEvent e) =>
        await d.AnalyzeAsync(e, CancellationToken.None);

    [Fact]
    public void Le_detecteur_traite_les_evenements_reseau()
    {
        var d = Detector();
        Assert.True(d.Handles(Connection("8.8.8.8", 443, null)));
        Assert.True(d.Handles(Listening("0.0.0.0", 80, null)));
    }

    [Fact]
    public async Task Port_nouveau_sur_toutes_les_interfaces_depuis_Downloads_est_High()
    {
        var f = Assert.Single(await Run(Detector(135, 445), Listening("0.0.0.0", 4444, Downloads)));
        Assert.Equal("D03-LISTEN-NEW", f.RuleId);
        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal(0.7, f.Confidence);
    }

    [Fact]
    public async Task Port_nouveau_depuis_Program_Files_est_Medium()
    {
        var f = Assert.Single(await Run(Detector(135), Listening("0.0.0.0", 4444, Path.Combine(ProgramFiles, "App", "app.exe"))));
        Assert.Equal(Severity.Medium, f.Severity);
        Assert.Equal(0.5, f.Confidence);
    }

    [Fact]
    public async Task Port_deja_dans_la_baseline_ne_donne_rien() =>
        Assert.Empty(await Run(Detector(135, 445), Listening("0.0.0.0", 135, null)));

    [Fact]
    public async Task Port_en_ecoute_sur_loopback_ne_donne_rien() =>
        Assert.Empty(await Run(Detector(), Listening("127.0.0.1", 4444, Downloads)));

    [Fact]
    public async Task Port_inhabituel_vers_IP_publique_donne_RARE_PORT()
    {
        var findings = await Run(Detector(), Connection("203.0.113.50", 4444, Path.Combine(ProgramFiles, "App", "app.exe")));
        var f = Assert.Single(findings);
        Assert.Equal("D03-CONN-RARE-PORT", f.RuleId);
        Assert.Equal(Severity.Low, f.Severity);
    }

    [Fact]
    public async Task Port_courant_vers_IP_publique_depuis_Program_Files_ne_donne_rien() =>
        Assert.Empty(await Run(Detector(), Connection("8.8.8.8", 443, Path.Combine(ProgramFiles, "App", "app.exe"))));

    [Fact]
    public async Task Connexion_vers_IP_privee_ne_donne_rien() =>
        Assert.Empty(await Run(Detector(), Connection("192.168.1.20", 4444, Downloads)));

    [Fact]
    public async Task Programme_inconnu_vers_IP_publique_donne_UNKNOWN_APP()
    {
        var findings = await Run(Detector(), Connection("8.8.8.8", 443, Downloads));
        var f = Assert.Single(findings);
        Assert.Equal("D03-CONN-UNKNOWN-APP", f.RuleId);
        Assert.Equal(0.2, f.Confidence);
    }

    [Fact]
    public async Task Image_illisible_ne_donne_pas_UNKNOWN_APP() =>
        Assert.Empty(await Run(Detector(), Connection("8.8.8.8", 443, null)));

    [Fact]
    public async Task Scenario_S2_donne_RARE_PORT_et_UNKNOWN_APP()
    {
        var ids = (await Run(Detector(), Connection("203.0.113.50", 4444, Downloads))).Select(f => f.RuleId).ToList();
        Assert.Contains("D03-CONN-RARE-PORT", ids);
        Assert.Contains("D03-CONN-UNKNOWN-APP", ids);
    }

    // ---------- balisage ----------

    private static async Task<bool> FeedBeacon(NetworkDetector d, params int[] offsetsSeconds)
    {
        bool fired = false;
        foreach (int s in offsetsSeconds)
        {
            var findings = await Run(d, Connection("203.0.113.50", 443, Path.Combine(ProgramFiles, "App", "app.exe"), at: T0.AddSeconds(s)));
            if (findings.Any(f => f.RuleId == "D03-BEACONING")) fired = true;
        }
        return fired;
    }

    [Fact]
    public async Task Cinq_connexions_a_60_secondes_donnent_BEACONING() =>
        Assert.True(await FeedBeacon(Detector(), 0, 60, 120, 180, 240));

    [Fact]
    public async Task Intervalles_irreguliers_ne_donnent_pas_BEACONING() =>
        Assert.False(await FeedBeacon(Detector(), 0, 10, 100, 125, 260));

    [Fact]
    public async Task Quatre_connexions_regulieres_ne_suffisent_pas() =>
        Assert.False(await FeedBeacon(Detector(), 0, 60, 120, 180));

    [Fact]
    public async Task Connexions_regulieres_mais_trop_espacees_ne_donnent_rien() =>
        Assert.False(await FeedBeacon(Detector(), 0, 100, 200, 300, 400));

    [Fact]
    public async Task Une_seule_alerte_par_serie()
    {
        var d = Detector();
        Assert.True(await FeedBeacon(d, 0, 60, 120, 180, 240));
        Assert.False(await FeedBeacon(d, 300));   // 6e connexion : la série a été remise à zéro
    }

    [Fact]
    public async Task Le_balisage_vers_une_IP_privee_est_ignore()
    {
        var d = Detector();
        bool fired = false;
        foreach (int s in new[] { 0, 60, 120, 180, 240 })
        {
            var findings = await Run(d, Connection("192.168.1.20", 443, null, at: T0.AddSeconds(s)));
            fired |= findings.Any(f => f.RuleId == "D03-BEACONING");
        }
        Assert.False(fired);
    }
}
