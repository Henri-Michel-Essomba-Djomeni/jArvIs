using JArvIs.Core.Models;
using JArvIs.Sensors.D02;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace JArvIs.Tests.Sensors;

public class BehaviorDetectorTests
{
    private static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    private static SecurityEvent Ev(string path, string? cmd = null, int ppid = 100, int pid = 200)
    {
        var data = new Dictionary<string, string> { ["ParentProcessId"] = ppid.ToString() };
        if (cmd is not null) data["CommandLine"] = cmd;
        return new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.Process", "ProcessStarted", pid, path, null, data);
    }

    private static BehaviorDetector Detector(Func<int, string?>? parent = null) =>
        new(NullLogger<BehaviorDetector>.Instance, parent ?? (_ => null));

    private static async Task<string[]> Rules(BehaviorDetector d, SecurityEvent e) =>
        (await d.AnalyzeAsync(e, CancellationToken.None)).Select(f => f.RuleId).ToArray();

    [Fact]
    public async Task Svchost_depuis_Downloads_est_un_masquerade()
    {
        var rules = await Rules(Detector(), Ev(@"C:\Users\bob\Downloads\svchost.exe"));
        Assert.Contains("D02-PROC-MASQUERADE", rules);
    }

    [Fact]
    public async Task Vrai_svchost_System32_ne_donne_aucun_finding()
    {
        var rules = await Rules(Detector(), Ev(Path.Combine(Win, "System32", "svchost.exe")));
        Assert.Empty(rules);
    }

    [Fact]
    public async Task Explorer_dans_le_dossier_Windows_est_legitime()
    {
        var rules = await Rules(Detector(), Ev(Path.Combine(Win, "explorer.exe")));
        Assert.Empty(rules);
    }

    [Fact]
    public async Task Svchost_dans_le_dossier_Windows_racine_est_suspect()
    {
        var rules = await Rules(Detector(), Ev(Path.Combine(Win, "svchost.exe")));
        Assert.Contains("D02-PROC-MASQUERADE", rules);
    }

    [Theory]
    [InlineData(@"C:\Users\bob\AppData\Local\Temp\a.exe", true)]
    [InlineData(@"C:\Users\bob\Downloads\a.exe", true)]
    [InlineData(@"C:\Users\bob\AppData\Roaming\a.exe", true)]
    [InlineData(@"C:\Users\bob\AppData\Local\Programs\App\a.exe", false)]
    [InlineData(@"C:\Program Files\App\a.exe", false)]
    public async Task Emplacement_a_risque(string path, bool expected)
    {
        var rules = await Rules(Detector(), Ev(path));
        Assert.Equal(expected, rules.Contains("D02-PROC-RISKY-LOCATION"));
    }

    [Fact]
    public async Task PowerShell_encode_est_detecte()
    {
        var path = Path.Combine(Win, "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        Assert.Contains("D02-PROC-ENCODED-POWERSHELL", await Rules(Detector(), Ev(path, "powershell.exe -NoP -EncodedCommand SQBFAFgA")));
        Assert.Contains("D02-PROC-ENCODED-POWERSHELL", await Rules(Detector(), Ev(path, "powershell -enc SQBFAFgA")));
        Assert.DoesNotContain("D02-PROC-ENCODED-POWERSHELL", await Rules(Detector(), Ev(path, "powershell -File script.ps1")));
    }

    [Fact]
    public async Task Cmd_lance_par_Word_est_detecte()
    {
        var d = Detector(pid => pid == 100 ? "WINWORD" : null);
        var rules = await Rules(d, Ev(Path.Combine(Win, "System32", "cmd.exe"), "cmd /c whoami", ppid: 100));
        Assert.Contains("D02-PROC-OFFICE-SHELL", rules);
    }

    [Fact]
    public async Task Cmd_lance_par_Explorer_nest_pas_detecte()
    {
        var d = Detector(pid => pid == 100 ? "explorer" : null);
        var rules = await Rules(d, Ev(Path.Combine(Win, "System32", "cmd.exe"), "cmd", ppid: 100));
        Assert.DoesNotContain("D02-PROC-OFFICE-SHELL", rules);
    }

    [Fact]
    public void Handles_seulement_ProcessStarted_de_D02()
    {
        var d = Detector();
        Assert.True(d.Handles(Ev(@"C:\a.exe")));
        var other = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D03.Network", "ConnectionOpened",
            1, null, null, new Dictionary<string, string>());
        Assert.False(d.Handles(other));
    }
}
