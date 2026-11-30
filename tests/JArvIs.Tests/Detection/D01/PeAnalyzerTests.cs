using System.Security.Cryptography;
using JArvIs.Detection.D01.Heuristics;

namespace JArvIs.Tests.Detection.D01;

public sealed class PeAnalyzerTests
{
    // ── Entropie ────────────────────────────────────────────────────────

    [Fact]
    public void Entropy_RandomBytes64K_IsCloseToEight()
    {
        var data = RandomNumberGenerator.GetBytes(65536);
        var entropy = PeAnalyzer.Entropy(data);

        Assert.True(entropy > 7.9, $"L'entropie de données aléatoires devrait être > 7,9, obtenu {entropy:F4}");
        Assert.True(entropy <= 8.0, $"L'entropie ne peut pas dépasser 8, obtenu {entropy:F4}");
    }

    [Fact]
    public void Entropy_AllZeros_IsZero()
    {
        var data = new byte[4096];
        var entropy = PeAnalyzer.Entropy(data);

        Assert.Equal(0.0, entropy);
    }

    [Fact]
    public void Entropy_EmptyBuffer_IsZero()
    {
        var entropy = PeAnalyzer.Entropy(ReadOnlySpan<byte>.Empty);

        Assert.Equal(0.0, entropy);
    }

    // ── Logique des sections ────────────────────────────────────────────

    [Fact]
    public void AnalyzeSections_HighEntropy4K_ProducesHighEntropyFinding()
    {
        var sections = new[]
        {
            new PeAnalyzer.SectionInfo(".text", 4096, 7.5)
        };

        var findings = PeAnalyzer.AnalyzeSections(sections, Guid.NewGuid());

        var f = Assert.Single(findings);
        Assert.Equal("D01-HEUR-HIGH-ENTROPY", f.RuleId);
        Assert.Contains(".text", f.Summary);
    }

    [Fact]
    public void AnalyzeSections_SectionUnder4K_WithHighEntropy_ProducesNothing()
    {
        var sections = new[]
        {
            new PeAnalyzer.SectionInfo(".data", 4095, 7.9)
        };

        var findings = PeAnalyzer.AnalyzeSections(sections, Guid.NewGuid());

        Assert.Empty(findings);
    }

    [Theory]
    [InlineData("UPX0")]
    [InlineData("upx0")]
    [InlineData("UPX1")]
    [InlineData(".aspack")]
    [InlineData(".THEMIDA")]
    [InlineData(".vmp0")]
    public void AnalyzeSections_PackerSectionName_ProducesPackerFinding(string sectionName)
    {
        var sections = new[]
        {
            new PeAnalyzer.SectionInfo(sectionName, 1024, 3.0)
        };

        var findings = PeAnalyzer.AnalyzeSections(sections, Guid.NewGuid());

        var f = Assert.Single(findings);
        Assert.Equal("D01-HEUR-PACKER", f.RuleId);
    }

    [Fact]
    public void AnalyzeSections_MultipleSuspiciousSections_ProducesOneFindingEach()
    {
        var eventId = Guid.NewGuid();
        var sections = new[]
        {
            new PeAnalyzer.SectionInfo("UPX0", 8192, 7.5),
            new PeAnalyzer.SectionInfo("UPX1", 8192, 7.8),
            new PeAnalyzer.SectionInfo(".aspack", 4096, 7.3)
        };

        var findings = PeAnalyzer.AnalyzeSections(sections, eventId);

        Assert.Equal(2, findings.Count);
        Assert.Single(findings, f => f.RuleId == "D01-HEUR-HIGH-ENTROPY");
        Assert.Single(findings, f => f.RuleId == "D01-HEUR-PACKER");
    }

    // ── CountSuspiciousApis ─────────────────────────────────────────────

    [Fact]
    public void CountSuspiciousApis_TwoApis_ReturnsNoFinding()
    {
        var data = System.Text.Encoding.ASCII.GetBytes(
            "some code VirtualAllocEx more code WriteProcessMemory end");

        var (count, _) = PeAnalyzer.CountSuspiciousApis(data);
        var finding = PeAnalyzer.AnalyzeSuspiciousApis(data, Guid.NewGuid());

        Assert.Equal(2, count);
        Assert.Null(finding);
    }

    [Fact]
    public void CountSuspiciousApis_ThreeDistinct_ReturnsOneFindingListingThem()
    {
        var data = System.Text.Encoding.ASCII.GetBytes(
            "VirtualAllocEx WriteProcessMemory CreateRemoteThread");

        var (count, names) = PeAnalyzer.CountSuspiciousApis(data);
        var finding = PeAnalyzer.AnalyzeSuspiciousApis(data, Guid.NewGuid());

        Assert.Equal(3, count);
        Assert.Contains("VirtualAllocEx", names);
        Assert.Contains("WriteProcessMemory", names);
        Assert.Contains("CreateRemoteThread", names);

        Assert.NotNull(finding);
        Assert.Equal("D01-HEUR-SUSPICIOUS-APIS", finding.RuleId);
        Assert.Equal(JArvIs.Core.Models.Severity.Medium, finding.Severity);
        Assert.Equal(0.5, finding.Confidence);
        Assert.Contains("VirtualAllocEx", finding.Summary);
        Assert.Contains("WriteProcessMemory", finding.Summary);
        Assert.Contains("CreateRemoteThread", finding.Summary);
    }

    [Fact]
    public void CountSuspiciousApis_SameApiThreeTimes_ReturnsNoFinding()
    {
        var data = System.Text.Encoding.ASCII.GetBytes(
            "VirtualAllocEx VirtualAllocEx VirtualAllocEx");

        var (count, _) = PeAnalyzer.CountSuspiciousApis(data);
        var finding = PeAnalyzer.AnalyzeSuspiciousApis(data, Guid.NewGuid());

        Assert.Equal(1, count);
        Assert.Null(finding);
    }

    // ── Fichiers non PE ─────────────────────────────────────────────────

    [Fact]
    public void Analyze_TextFile_ReturnsEmpty_NoException()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, "Ceci est un fichier texte ordinaire.");
            var analyzer = new PeAnalyzer(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<PeAnalyzer>.Instance);

            var findings = analyzer.Analyze(tempFile, Guid.NewGuid());

            Assert.Empty(findings);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Analyze_EmptyFile_ReturnsEmpty_NoException()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempFile, []);
            var analyzer = new PeAnalyzer(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<PeAnalyzer>.Instance);

            var findings = analyzer.Analyze(tempFile, Guid.NewGuid());

            Assert.Empty(findings);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Analyze_TruncatedMzFile_ReturnsEmpty_NoException()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            // Juste l'en-tête MZ sans rien d'autre
            File.WriteAllBytes(tempFile, "MZ"u8.ToArray());
            var analyzer = new PeAnalyzer(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<PeAnalyzer>.Instance);

            var findings = analyzer.Analyze(tempFile, Guid.NewGuid());

            Assert.Empty(findings);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Analyze_RealRuntimeDll_NoException_CoherentResult()
    {
        // Utiliser la DLL du runtime .NET comme PE réel
        var runtimeDll = typeof(object).Assembly.Location;
        Assert.True(File.Exists(runtimeDll), $"DLL du runtime introuvable : {runtimeDll}");

        var analyzer = new PeAnalyzer(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PeAnalyzer>.Instance);

        var findings = analyzer.Analyze(runtimeDll, Guid.NewGuid());

        // Ne doit jamais lever d'exception ; le résultat est cohérent
        Assert.NotNull(findings);
        // Aucune assertion sur le contenu exact : le runtime peut varier
    }

    [Fact]
    public void StartsWithMz_TextFile_ReturnsFalse()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, "Hello, world!");
            Assert.False(PeAnalyzer.StartsWithMz(tempFile));
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void StartsWithMz_RuntimeDll_ReturnsTrue()
    {
        var runtimeDll = typeof(object).Assembly.Location;
        Assert.True(PeAnalyzer.StartsWithMz(runtimeDll));
    }
}
