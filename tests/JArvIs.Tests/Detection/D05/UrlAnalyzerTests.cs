using JArvIs.Core.Models;
using JArvIs.Detection.D05;
using Xunit;

namespace JArvIs.Tests.Detection.D05;

public class UrlAnalyzerTests
{
    private static readonly DomainLists Lists = new(
        brands: new[]
        {
            "google.com", "microsoft.com", "apple.com", "paypal.com", "facebook.com", "instagram.com",
            "whatsapp.com", "amazon.com", "netflix.com", "orange.cm", "mtn.cm"
        },
        badDomains: new[] { "malware-demo.example" },
        twoLevelSuffixes: new[] { "co.uk", "com.au", "co.za", "com.cm", "co.cm" });

    private static readonly UrlAnalyzer Analyzer = new(Lists);

    private static List<string> Rules(string url) => Analyzer.Analyze(url).Findings.Select(f => f.RuleId).ToList();

    // ---- Outils de domaine ----

    [Theory]
    [InlineData("mail.exemple.co.uk", "exemple.co.uk")]
    [InlineData("www.example.com", "example.com")]
    [InlineData("example.com", "example.com")]
    [InlineData("a.b.c.orange.cm", "orange.cm")]
    [InlineData("boutique.mtn.com.cm", "mtn.com.cm")]
    [InlineData("localhost", "localhost")]
    public void Registrable_domain_is_found(string host, string expected)
        => Assert.Equal(expected, DomainTools.RegistrableDomain(host, Lists.TwoLevelSuffixes));

    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("microsoft", "microsooft", 1)]
    [InlineData("paypal", "paypa1", 1)]
    [InlineData("google", "gooogle", 1)]
    [InlineData("same", "same", 0)]
    [InlineData("", "abc", 3)]
    [InlineData("abc", "", 3)]
    public void Levenshtein_distance_is_correct(string a, string b, int expected)
        => Assert.Equal(expected, DomainTools.Levenshtein(a, b));

    // ---- Exemples du chapitre 19.4 ----

    [Fact]
    public void Lookalike_domain_is_flagged()
        => Assert.Contains("D05-LOOKALIKE", Rules("https://microsooft-login.example/verify"));

    [Fact]
    public void Brand_inside_another_domain_is_flagged()
        => Assert.Contains("D05-BRAND-IN-HOST", Rules("https://paypal-secure-login.example/"));

    [Theory]
    [InlineData("https://www.microsoft.com/fr-fr")]
    [InlineData("https://mail.google.com")]
    [InlineData("https://www.paypal.com/signin/verify")]
    public void Real_brand_sites_have_nothing_of_Medium_or_more(string url)
        => Assert.DoesNotContain(Analyzer.Analyze(url).Findings, f => f.Severity >= Severity.Medium);

    [Fact]
    public void Ip_address_over_http_with_login_path_gives_three_findings()
    {
        var rules = Rules("http://203.0.113.50/login");
        Assert.Contains("D05-HOST-IP", rules);
        Assert.Contains("D05-NO-HTTPS", rules);
        Assert.Contains("D05-LOGIN-KEYWORDS", rules);
    }

    [Fact]
    public void Punycode_label_is_flagged()
        => Assert.Contains("D05-PUNYCODE", Rules("https://xn--80ak6aa92e.example"));

    // ---- Les autres règles ----

    [Fact]
    public void Bad_domain_is_Critical_and_its_subdomains_too()
    {
        var finding = Assert.Single(
            Analyzer.Analyze("https://login.malware-demo.example/x").Findings, f => f.RuleId == "D05-BAD-DOMAIN");
        Assert.Equal(Severity.Critical, finding.Severity);
        Assert.Equal(1.0, finding.Confidence);
    }

    [Fact]
    public void Lookalike_works_with_a_two_level_suffix()
        => Assert.Contains("D05-LOOKALIKE", Rules("https://microsooft.co.uk/"));

    [Fact]
    public void Short_labels_are_ignored_by_lookalike()
        => Assert.DoesNotContain("D05-LOOKALIKE", Rules("https://gogl.example/"));

    [Fact]
    public void Many_subdomains_are_flagged()
        => Assert.Contains("D05-MANY-SUBDOMAINS", Rules("https://a.b.c.d.example.org/"));

    [Fact]
    public void Known_shortener_is_flagged()
        => Assert.Contains("D05-SHORTENER", Rules("https://bit.ly/abc"));

    [Fact]
    public void Suspicious_extension_is_flagged()
        => Assert.Contains("D05-SUSPICIOUS-TLD", Rules("https://exemple.xyz/"));

    [Fact]
    public void Localhost_over_http_is_not_flagged_for_https()
        => Assert.DoesNotContain("D05-NO-HTTPS", Rules("http://localhost:8080/"));

    [Fact]
    public void Plain_http_is_flagged()
        => Assert.Contains("D05-NO-HTTPS", Rules("http://exemple.example/"));

    // ---- Verdicts et adresses invalides ----

    [Fact]
    public void Verdict_is_Dangerous_for_a_bad_domain()
        => Assert.Equal("Dangereux", Analyzer.Analyze("https://malware-demo.example/").Verdict);

    [Fact]
    public void Verdict_is_Dangerous_for_a_lookalike()
        => Assert.Equal("Dangereux", Analyzer.Analyze("https://microsooft-login.example/verify").Verdict);

    [Fact]
    public void Verdict_is_Suspect_for_a_Medium_finding()
        => Assert.Equal("Suspect", Analyzer.Analyze("http://203.0.113.50/login").Verdict);

    [Fact]
    public void Verdict_is_nothing_unusual_when_only_Low_findings()
        => Assert.Equal("Rien d'anormal", Analyzer.Analyze("http://exemple.example/").Verdict);

    [Theory]
    [InlineData("pas une adresse")]
    [InlineData("")]
    [InlineData("mailto:quelquun@example.com")]
    public void Invalid_url_gives_no_finding_and_an_explicit_verdict(string url)
    {
        var result = Analyzer.Analyze(url);
        Assert.Empty(result.Findings);
        Assert.Equal("Non analysable", result.Verdict);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Null_url_does_not_throw()
        => Assert.Equal("Non analysable", Analyzer.Analyze(null).Verdict);
}