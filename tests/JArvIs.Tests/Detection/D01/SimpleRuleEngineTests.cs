using System.Text;
using JArvIs.Core.Models;
using JArvIs.Detection.D01.Rules;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class SimpleRuleEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SimpleRuleEngine _engine;

    public SimpleRuleEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_rules_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _engine = new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
    }

    [Fact]
    public void LoadRules_MissingFolder_DoesNotThrow_AndReturnsEmpty()
    {
        var missingFolder = Path.Combine(_tempDir, "absent_directory");

        _engine.LoadRules(missingFolder);

        var matches = _engine.ScanBytes("hello world"u8.ToArray());
        Assert.Empty(matches);
    }

    [Fact]
    public void RuleAll_MatchesOnlyWhenAllPatternsPresent()
    {
        WriteRuleFile("rule-all.jvrule.json", """
        {
          "id": "RULE-ALL",
          "description": "Tous les motifs requis",
          "severity": "High",
          "match": "all",
          "patterns": [
            { "type": "ascii", "value": "FIRST-PATTERN" },
            { "type": "ascii", "value": "SECOND-PATTERN" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        // Aucun motif
        Assert.Empty(_engine.ScanBytes("RIEN DU TOUT"u8.ToArray()));

        // Seulement le premier
        Assert.Empty(_engine.ScanBytes("FIRST-PATTERN ONLY"u8.ToArray()));

        // Seulement le second
        Assert.Empty(_engine.ScanBytes("SECOND-PATTERN ONLY"u8.ToArray()));

        // Les deux motifs présents
        var matches = _engine.ScanBytes("FIRST-PATTERN et ensuite SECOND-PATTERN"u8.ToArray());
        Assert.Single(matches);
        Assert.Equal("RULE-ALL", matches[0].RuleId);
        Assert.Equal(Severity.High, matches[0].Severity);
    }

    [Fact]
    public void RuleAny_MatchesWhenAtLeastOnePatternPresent_AndReportedOnce()
    {
        WriteRuleFile("rule-any.jvrule.json", """
        {
          "id": "RULE-ANY",
          "description": "Un seul motif suffit",
          "severity": "Medium",
          "match": "any",
          "patterns": [
            { "type": "ascii", "value": "TOKEN-ONE" },
            { "type": "ascii", "value": "TOKEN-TWO" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        // Premier motif seul
        var m1 = _engine.ScanBytes("PREFIX TOKEN-ONE SUFFIX"u8.ToArray());
        Assert.Single(m1);
        Assert.Equal("RULE-ANY", m1[0].RuleId);

        // Deuxième motif seul
        var m2 = _engine.ScanBytes("PREFIX TOKEN-TWO SUFFIX"u8.ToArray());
        Assert.Single(m2);
        Assert.Equal("RULE-ANY", m2[0].RuleId);

        // Les deux présents -> rapporté UNE SEULE FOIS
        var mBoth = _engine.ScanBytes("TOKEN-ONE et TOKEN-TWO"u8.ToArray());
        Assert.Single(mBoth);
        Assert.Equal("RULE-ANY", mBoth[0].RuleId);
    }

    [Fact]
    public void HexPattern_FindsSequenceAtBeginningOfBuffer()
    {
        WriteRuleFile("rule-mz.jvrule.json", """
        {
          "id": "RULE-MZ-HEADER",
          "description": "En-tête MZ détecté",
          "severity": "Info",
          "match": "all",
          "patterns": [
            { "type": "hex", "value": "4D 5A 90 00" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        byte[] buffer = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
        var matches = _engine.ScanBytes(buffer);

        Assert.Single(matches);
        Assert.Equal("RULE-MZ-HEADER", matches[0].RuleId);
    }

    [Fact]
    public void PatternCrossingBoundaryOfTwoOneMegabyteBlocks_IsDetected()
    {
        const string crossingToken = "BOUNDARY-CROSSING-SECRET-TOKEN";
        WriteRuleFile("rule-boundary.jvrule.json", $$"""
        {
          "id": "RULE-BOUNDARY",
          "description": "Motif à cheval sur frontière 1 Mo",
          "severity": "Critical",
          "match": "all",
          "patterns": [
            { "type": "ascii", "value": "{{crossingToken}}" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        const int blockSize = 1024 * 1024;
        var totalSize = 2 * blockSize;
        var buffer = new byte[totalSize];

        // Placer le motif à cheval : début 10 octets avant la fin du 1er bloc (1 Mo - 10)
        var tokenBytes = Encoding.ASCII.GetBytes(crossingToken);
        var startOffset = blockSize - 10;
        tokenBytes.CopyTo(buffer.AsSpan(startOffset));

        // Test en mémoire
        var memMatches = _engine.ScanBytes(buffer);
        Assert.Single(memMatches);
        Assert.Equal("RULE-BOUNDARY", memMatches[0].RuleId);

        // Test sur fichier
        var filePath = Path.Combine(_tempDir, "boundary.bin");
        File.WriteAllBytes(filePath, buffer);

        var fileMatches = _engine.ScanFile(filePath);
        Assert.Single(fileMatches);
        Assert.Equal("RULE-BOUNDARY", fileMatches[0].RuleId);
    }

    [Fact]
    public void Utf16Pattern_MatchesUtf16Encoding_AndNotAscii()
    {
        const string secretWord = "CLASSIFIED_TEXT";
        WriteRuleFile("rule-utf16.jvrule.json", $$"""
        {
          "id": "RULE-UTF16-ONLY",
          "description": "Motif UTF-16",
          "severity": "High",
          "match": "all",
          "patterns": [
            { "type": "utf16", "value": "{{secretWord}}" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        // ASCII seul ne doit pas matcher
        var asciiBuffer = Encoding.ASCII.GetBytes(secretWord);
        Assert.Empty(_engine.ScanBytes(asciiBuffer));

        // UTF-16 LE doit matcher
        var utf16Buffer = Encoding.Unicode.GetBytes(secretWord);
        var matches = _engine.ScanBytes(utf16Buffer);
        Assert.Single(matches);
        Assert.Equal("RULE-UTF16-ONLY", matches[0].RuleId);
    }

    [Fact]
    public void InvalidJsonRules_AreIgnored_AndValidRulesAreLoaded()
    {
        // 1. Règle valide
        WriteRuleFile("valid.jvrule.json", """
        {
          "id": "RULE-VALID",
          "description": "Règle valide",
          "severity": "Low",
          "match": "all",
          "patterns": [ { "type": "ascii", "value": "VALID-PAYLOAD" } ]
        }
        """);

        // 2. JSON invalide
        WriteRuleFile("syntax_error.jvrule.json", "{ id: not-valid-json ");

        // 3. Hex invalide
        WriteRuleFile("bad_hex.jvrule.json", """
        {
          "id": "RULE-BAD-HEX",
          "severity": "Low",
          "match": "all",
          "patterns": [ { "type": "hex", "value": "ZZ 99" } ]
        }
        """);

        // 4. Sévérité inconnue
        WriteRuleFile("bad_sev.jvrule.json", """
        {
          "id": "RULE-BAD-SEV",
          "severity": "SuperBad",
          "match": "all",
          "patterns": [ { "type": "ascii", "value": "TEST" } ]
        }
        """);

        // 5. ID vide
        WriteRuleFile("empty_id.jvrule.json", """
        {
          "id": "   ",
          "severity": "Low",
          "match": "all",
          "patterns": [ { "type": "ascii", "value": "TEST" } ]
        }
        """);

        _engine.LoadRules(_tempDir);

        var matches = _engine.ScanBytes("VALID-PAYLOAD TEST"u8.ToArray());
        Assert.Single(matches);
        Assert.Equal("RULE-VALID", matches[0].RuleId);
    }

    [Fact]
    public void FileLargerThan50MB_StopsScanningAt50MB_WithoutException()
    {
        WriteRuleFile("rule-large.jvrule.json", """
        {
          "id": "RULE-BEYOND-LIMIT",
          "description": "Motif placé au-delà de 50 Mo",
          "severity": "Medium",
          "match": "all",
          "patterns": [
            { "type": "ascii", "value": "BEYOND-FIFTY-MEGS" }
          ]
        }
        """);
        _engine.LoadRules(_tempDir);

        var filePath = Path.Combine(_tempDir, "large_file.bin");
        using (var fs = File.Create(filePath))
        {
            // Définir la longueur à 60 Mo sans allouer tout l'espace sur disque
            fs.SetLength(60L * 1024 * 1024);
            // Écrire le motif à 55 Mo (au-delà de la limite de 50 Mo)
            fs.Seek(55L * 1024 * 1024, SeekOrigin.Begin);
            fs.Write("BEYOND-FIFTY-MEGS"u8);
        }

        var matches = _engine.ScanFile(filePath);

        // La lecture s'est arrêtée à 50 Mo, donc le motif à 55 Mo n'est pas vu
        Assert.Empty(matches);
    }

    private void WriteRuleFile(string fileName, string content)
    {
        File.WriteAllText(Path.Combine(_tempDir, fileName), content);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }
}
