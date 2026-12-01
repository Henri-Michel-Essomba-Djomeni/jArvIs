using JArvIs.Core.Models;
using JArvIs.Detection.D04;
using Xunit;

namespace JArvIs.Tests.Detection.D04;

public class SampleEmailTests
{
    /// <summary>Remonte depuis le dossier de test jusqu'à la racine du dépôt (celle qui contient samples/emails).</summary>
    private static string SamplePath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "emails", fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"samples/emails/{fileName} introuvable depuis {AppContext.BaseDirectory}");
    }

    [Fact]
    public void Phishing_demo_is_dangerous_with_the_expected_findings()
    {
        var result = new EmlAnalyzer().AnalyzeFile(SamplePath("phishing-demo.eml"));

        var rules = result.Findings.Select(f => f.RuleId).ToList();
        Assert.Contains("D04-LINK-MISMATCH", rules);
        Assert.Contains("D04-ATTACH-DOUBLE-EXT", rules);
        Assert.Contains("D04-URGENCY", rules);
        Assert.Equal("Dangereux", result.Verdict);
    }

    [Fact]
    public void Legit_demo_has_nothing_of_Medium_or_more_and_is_normal()
    {
        var result = new EmlAnalyzer().AnalyzeFile(SamplePath("legit-demo.eml"));

        Assert.DoesNotContain(result.Findings, f => f.Severity >= Severity.Medium);
        Assert.Equal("Rien d'anormal", result.Verdict);
    }
}