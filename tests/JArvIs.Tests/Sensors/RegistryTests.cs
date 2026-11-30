using JArvIs.Core.Models;
using JArvIs.Sensors.D02;
using JArvIs.Sensors.D02.Registry;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class RegistryTests
{
    private const string RunKey = @"HKU\S-1-5-21-1\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WinlogonKey = @"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string IfeoKey = @"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\notepad.exe";

    private static Dictionary<RegistryValueId, string> Snap(params (string name, string value)[] values) =>
        values.ToDictionary(v => new RegistryValueId(RunKey, v.name), v => v.value);

    // ---------- comparaison de deux relevés ----------

    [Fact]
    public void Premier_tour_sans_evenement() =>
        Assert.Empty(RegistryDiff.Compute(null, Snap(("App", @"C:\a.exe"))));

    [Fact]
    public void Valeur_ajoutee_detectee()
    {
        var changes = RegistryDiff.Compute(Snap(("A", "1.exe")), Snap(("A", "1.exe"), ("B", "2.exe")));
        var c = Assert.Single(changes);
        Assert.Equal("B", c.ValueName);
        Assert.Null(c.OldValue);
        Assert.Equal("2.exe", c.NewValue);
    }

    [Fact]
    public void Valeur_modifiee_detectee()
    {
        var c = Assert.Single(RegistryDiff.Compute(Snap(("A", "1.exe")), Snap(("A", "9.exe"))));
        Assert.Equal("1.exe", c.OldValue);
        Assert.Equal("9.exe", c.NewValue);
    }

    [Fact]
    public void Rien_de_nouveau_rien_a_signaler() =>
        Assert.Empty(RegistryDiff.Compute(Snap(("A", "1.exe")), Snap(("A", "1.exe"))));

    // ---------- extraction du chemin ----------

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" /silent", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Users\\bob\\AppData\\Roaming\\x.exe -run", "C:\\Users\\bob\\AppData\\Roaming\\x.exe")]
    [InlineData("explorer.exe", "explorer.exe")]
    [InlineData("pas de programme ici", null)]
    [InlineData("", null)]
    public void Extraction_du_programme_vise(string value, string? expected) =>
        Assert.Equal(expected, RegistryPathExtractor.Extract(value));

    // ---------- règles du détecteur ----------

    private static BehaviorDetector Detector() => new(NullLogger<BehaviorDetector>.Instance, _ => null);

    private static SecurityEvent Reg(string key, string name, string newValue, string? oldValue = null, string? path = null)
    {
        var data = new Dictionary<string, string> { ["Key"] = key, ["ValueName"] = name, ["NewValue"] = newValue };
        if (oldValue is not null) data["OldValue"] = oldValue;
        return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.Registry", "RegistryValueSet", null, path, null, data);
    }

    private static async Task<IReadOnlyList<Finding>> Run(SecurityEvent e) =>
        await Detector().AnalyzeAsync(e, CancellationToken.None);

    [Fact]
    public async Task Run_ajoute_depuis_Temp_est_High()
    {
        var path = @"C:\Users\bob\AppData\Local\Temp\x.exe";
        var f = Assert.Single(await Run(Reg(RunKey, "Updater", path, path: path)));
        Assert.Equal("D02-RUN-KEY-ADDED", f.RuleId);
        Assert.Equal(Severity.High, f.Severity);
    }

    [Fact]
    public async Task Run_ajoute_depuis_Program_Files_est_Medium()
    {
        var path = @"C:\Program Files\App\app.exe";
        var f = Assert.Single(await Run(Reg(RunKey, "App", path, path: path)));
        Assert.Equal(Severity.Medium, f.Severity);
    }

    [Fact]
    public async Task Run_modifie_nest_pas_une_nouvelle_valeur() =>
        Assert.Empty(await Run(Reg(RunKey, "App", @"C:\b.exe", oldValue: @"C:\a.exe", path: @"C:\b.exe")));

    [Fact]
    public async Task Winlogon_Shell_modifie_est_detecte()
    {
        var f = Assert.Single(await Run(Reg(WinlogonKey, "Shell", "explorer.exe,evil.exe", oldValue: "explorer.exe")));
        Assert.Equal("D02-WINLOGON-MODIFIED", f.RuleId);
    }

    [Fact]
    public async Task Winlogon_Shell_normal_ne_donne_rien() =>
        Assert.Empty(await Run(Reg(WinlogonKey, "Shell", "EXPLORER.EXE", oldValue: "explorer.exe")));

    [Fact]
    public async Task Winlogon_Userinit_normal_et_modifie()
    {
        string normal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "system32", "userinit.exe") + ",";
        Assert.Empty(await Run(Reg(WinlogonKey, "Userinit", normal, oldValue: normal)));
        Assert.Single(await Run(Reg(WinlogonKey, "Userinit", normal + @"C:\evil.exe", oldValue: normal)));
    }

    [Fact]
    public async Task Debugger_IFEO_ajoute_est_High()
    {
        var f = Assert.Single(await Run(Reg(IfeoKey, "Debugger", @"C:\evil.exe", path: @"C:\evil.exe")));
        Assert.Equal("D02-IFEO-DEBUGGER", f.RuleId);
        Assert.Equal(Severity.High, f.Severity);
    }

    [Fact]
    public async Task Debugger_IFEO_deja_present_ne_donne_rien() =>
        Assert.Empty(await Run(Reg(IfeoKey, "Debugger", @"C:\b.exe", oldValue: @"C:\a.exe")));

    [Fact]
    public void Le_detecteur_traite_les_evenements_registre() =>
        Assert.True(Detector().Handles(Reg(RunKey, "A", "a.exe")));
}
