using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Sensors.D07;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public sealed class UsbDetectorTests : IDisposable
{
    private sealed class UsbFakePublisher : IEventPublisher
    {
        public List<SecurityEvent> Published { get; } = new();

        public ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct)
        {
            Published.Add(securityEvent);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeTrusted : ITrustedDevices
    {
        private readonly HashSet<string> _serials;
        public FakeTrusted(params string[] serials) => _serials = new HashSet<string>(serials, StringComparer.OrdinalIgnoreCase);
        public bool Contains(string? serialNumber) => serialNumber is not null && _serials.Contains(serialNumber);
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-usb-" + Guid.NewGuid().ToString("N"));
    private readonly UsbFakePublisher _pub = new();

    public UsbDetectorTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch { }
    }

    private UsbDetector Detector(params string[] trusted) =>
        new(NullLogger<UsbDetector>.Instance, _pub, new FakeTrusted(trusted));

    private static SecurityEvent Ev(string root, string? serial = "SN-1")
    {
        var data = new Dictionary<string, string> { ["Root"] = root, ["DriveLetter"] = "E:" };
        if (serial is not null) data["SerialNumber"] = serial;
        return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D07.Device", "DeviceArrived", null, null, null, data);
    }

    private async Task<Finding[]> Run(UsbDetector d, SecurityEvent e) =>
        (await d.AnalyzeAsync(e, CancellationToken.None)).ToArray();

    private void Touch(string relative, string content = "x")
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private int ScanRequests => _pub.Published.Count(p => p.Kind == "ScanRequested");

    [Fact]
    public async Task Autorun_inf_donne_D07_AUTORUN()
    {
        Touch("autorun.inf");
        var f = await Run(Detector("SN-1"), Ev(_root));
        var finding = Assert.Single(f);
        Assert.Equal("D07-AUTORUN", finding.RuleId);
        Assert.Equal(Severity.Medium, finding.Severity);
    }

    [Fact]
    public async Task Photos_jpg_exe_donne_D07_DOUBLE_EXT()
    {
        Touch("photos.jpg.exe");
        var f = await Run(Detector("SN-1"), Ev(_root));
        var dbl = Assert.Single(f, x => x.RuleId == "D07-DOUBLE-EXT");
        Assert.Equal(Severity.High, dbl.Severity);
        Assert.Contains(f, x => x.RuleId == "D07-ROOT-EXECUTABLE");
    }

    [Fact]
    public async Task Lnk_et_dossier_cache_donnent_D07_LNK_HIDDEN_FOLDER()
    {
        Touch("raccourci.lnk");
        string hidden = Path.Combine(_root, "cache");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, File.GetAttributes(hidden) | FileAttributes.Hidden);

        var f = await Run(Detector("SN-1"), Ev(_root));
        Assert.Contains(f, x => x.RuleId == "D07-LNK-HIDDEN-FOLDER");
    }

    [Fact]
    public async Task Lnk_sans_dossier_cache_ne_donne_pas_la_regle()
    {
        Touch("raccourci.lnk");
        var f = await Run(Detector("SN-1"), Ev(_root));
        Assert.DoesNotContain(f, x => x.RuleId == "D07-LNK-HIDDEN-FOLDER");
    }

    [Fact]
    public async Task Executable_a_la_racine_est_signale_mais_pas_dans_un_sous_dossier()
    {
        Touch("setup.exe");
        Assert.Contains(await Run(Detector("SN-1"), Ev(_root)), x => x.RuleId == "D07-ROOT-EXECUTABLE");

        File.Delete(Path.Combine(_root, "setup.exe"));
        Touch(Path.Combine("outils", "setup.exe"));
        Assert.DoesNotContain(await Run(Detector("SN-1"), Ev(_root)), x => x.RuleId == "D07-ROOT-EXECUTABLE");
    }

    [Fact]
    public async Task Support_inconnu_donne_D07_UNKNOWN_DEVICE()
    {
        var f = await Run(Detector(), Ev(_root, "SN-INCONNU"));
        var finding = Assert.Single(f);
        Assert.Equal("D07-UNKNOWN-DEVICE", finding.RuleId);
        Assert.Equal(Severity.Low, finding.Severity);
    }

    [Fact]
    public async Task Support_de_confiance_ne_donne_pas_D07_UNKNOWN_DEVICE()
    {
        var f = await Run(Detector("SN-1"), Ev(_root, "SN-1"));
        Assert.Empty(f);
    }

    [Fact]
    public async Task Numero_de_serie_absent_donne_quand_meme_D07_UNKNOWN_DEVICE()
    {
        var f = await Run(Detector("SN-1"), Ev(_root, serial: null));
        Assert.Contains(f, x => x.RuleId == "D07-UNKNOWN-DEVICE");
    }

    [Fact]
    public async Task Plus_de_100_executables_donnent_exactement_100_ScanRequested()
    {
        for (int i = 0; i < 150; i++) Touch(Path.Combine("programmes", $"p{i:000}.exe"));

        await Run(Detector("SN-1"), Ev(_root));

        Assert.Equal(100, ScanRequests);
        var first = _pub.Published.First(p => p.Kind == "ScanRequested");
        Assert.Equal("D01.Scan", first.Source);
        Assert.NotNull(first.Path);
        Assert.Equal(first.Path, first.Data["Path"]);
    }

    [Fact]
    public async Task Fichiers_non_analysables_ne_donnent_pas_de_ScanRequested()
    {
        Touch("notes.txt");
        Touch("photo.jpg");
        await Run(Detector("SN-1"), Ev(_root));
        Assert.Equal(0, ScanRequests);
    }

    [Fact]
    public async Task Dossier_de_5000_fichiers_le_parcours_s_arrete_sans_erreur()
    {
        for (int i = 0; i < 5000; i++) File.WriteAllText(Path.Combine(_root, $"f{i:0000}.txt"), "x");

        var f = await Run(Detector("SN-1"), Ev(_root));

        Assert.Empty(f);
    }

    [Fact]
    public async Task Racine_introuvable_ne_fait_pas_tomber_le_detecteur()
    {
        var f = await Run(Detector("SN-1"), Ev(Path.Combine(_root, "n-existe-pas")));
        Assert.Empty(f);
        Assert.Equal(0, ScanRequests);
    }

    [Fact]
    public void Handles_seulement_DeviceArrived_de_D07()
    {
        var d = Detector();
        Assert.True(d.Handles(Ev(_root)));
        var other = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D03.Network", "ConnectionOpened",
            1, null, null, new Dictionary<string, string>());
        Assert.False(d.Handles(other));
    }

    [Fact]
    public void TrustedDevicesStore_lit_la_liste_et_ignore_la_casse()
    {
        string file = Path.Combine(Path.GetTempPath(), "jarvis-trusted-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(file, "[\"ABCD-1234\", \"SN-9\"]");
            var store = new TrustedDevicesStore(file);
            Assert.True(store.Contains("abcd-1234"));
            Assert.True(store.Contains("SN-9"));
            Assert.False(store.Contains("AUTRE"));
            Assert.False(store.Contains(null));
            Assert.False(store.Contains(""));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void TrustedDevicesStore_fichier_absent_ou_illisible_ne_fait_confiance_a_personne()
    {
        string file = Path.Combine(Path.GetTempPath(), "jarvis-trusted-" + Guid.NewGuid().ToString("N") + ".json");
        Assert.False(new TrustedDevicesStore(file).Contains("SN-1"));
        try
        {
            File.WriteAllText(file, "pas du json");
            Assert.False(new TrustedDevicesStore(file).Contains("SN-1"));
        }
        finally { File.Delete(file); }
    }
}
