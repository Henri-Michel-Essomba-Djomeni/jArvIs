using System.Text.Json;
using JArvIs.Intelligence.Explanation;

namespace JArvIs.Tests.Intelligence.Explanation;

public class ExplanationRulesFileTests
{
    /// <summary>
    /// Liste des RuleId des chapitres 15 à 23 (constante du projet de tests, à compléter avec chaque nouvelle règle).
    /// </summary>
    private static readonly string[] KnownRuleIds =
    [
        "D01-HASH-KNOWN-BAD",
        "D01-HEUR-FROM-INTERNET",
        "D01-HEUR-HIGH-ENTROPY",
        "D01-HEUR-PACKER",
        "D01-HEUR-RISKY-LOCATION",
        "D01-HEUR-SUSPICIOUS-APIS",
        "D01-HEUR-UNSIGNED",
        "D01-RULE-EICAR",
        "D01-TRUST-KNOWN-GOOD-HASH",
        "D01-TRUST-MS-SIGNED",
        "D01-YARA-EICAR",
        "D02-IFEO-DEBUGGER",
        "D02-PROC-ENCODED-POWERSHELL",
        "D02-PROC-MASQUERADE",
        "D02-PROC-OFFICE-SHELL",
        "D02-PROC-RISKY-LOCATION",
        "D02-RUN-KEY-ADDED",
        "D02-WINLOGON-MODIFIED",
        "D03-BEACONING",
        "D03-CONN-RARE-PORT",
        "D03-CONN-UNKNOWN-APP",
        "D03-LISTEN-NEW",
        "D04-ATTACH-DOUBLE-EXT",
        "D04-ATTACH-MACRO",
        "D04-AUTH-FAIL",
        "D04-DISPLAY-NAME",
        "D04-LINK-IP",
        "D04-LINK-MISMATCH",
        "D04-LINK-PUNYCODE",
        "D04-SPOOF-REPLYTO",
        "D04-URGENCY",
        "D05-BAD-DOMAIN",
        "D05-BRAND-IN-HOST",
        "D05-HOST-IP",
        "D05-LOGIN-KEYWORDS",
        "D05-LOOKALIKE",
        "D05-MANY",
        "D05-NO-HTTPS",
        "D05-PUNYCODE",
        "D05-SHORTENER",
        "D05-SUSPICIOUS",
        "D06-MASS-MODIFY",
        "D07-AUTORUN",
        "D07-DOUBLE-EXT",
        "D07-LNK-HIDDEN-FOLDER",
        "D07-ROOT-EXECUTABLE",
        "D07-UNKNOWN-DEVICE",
        "D08-ADMINS",
        "D08-AUTOLOGON",
        "D08-BITLOCKER",
        "D08-DEFENDER",
        "D08-FIREWALL",
        "D08-GUEST",
        "D08-OUTDATED-SOFTWARE",
        "D08-RDP",
        "D08-RUN-RISKY",
        "D08-SMB1",
        "D08-UAC",
        "D08-UPDATES",
        "D09-REP-BAD-HASH",
        "D09-REP-BAD-IP",
        "D09-REP-CLEAN",
        "D09-REP-SUSPICIOUS",
        "D09-REP-UNKNOWN"
    ];

    [Fact]
    public void RepositoryFile_IsValidJson_WithOnlyFullSentences()
    {
        var path = Path.Combine(ExplanationTestData.FindRepoRoot(), "rules", "explanations.fr.json");
        Assert.True(File.Exists(path));

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));

        Assert.NotNull(map);
        foreach (var (key, sentence) in map!)
        {
            Assert.False(string.IsNullOrWhiteSpace(sentence), key);
            Assert.EndsWith(".", sentence.Trim());
        }
    }

    [Fact]
    public void EveryKnownRuleId_HasASentence()
    {
        var catalog = ExplanationTestData.RepoCatalog();

        var missing = KnownRuleIds.Where(id => string.IsNullOrWhiteSpace(catalog.Find(id))).ToList();

        Assert.True(missing.Count == 0, "RuleId sans phrase : " + string.Join(", ", missing));
    }

    [Fact]
    public void Find_WildcardPrefix_MatchesAnyYaraRule()
    {
        var catalog = ExplanationTestData.RepoCatalog();

        Assert.False(string.IsNullOrWhiteSpace(catalog.Find("D01-YARA-NOUVELLE-FAMILLE")));
    }

    [Fact]
    public void Find_UnknownRule_ReturnsNull()
    {
        Assert.Null(ExplanationTestData.RepoCatalog().Find("D99-INCONNUE"));
    }
}
