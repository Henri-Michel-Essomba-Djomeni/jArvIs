using System.Text;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Heuristics;
using JArvIs.Detection.D01.Rules;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class FileScanDetectorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _rulesDir;
    private readonly JArvIsPaths _paths;
    private readonly InMemoryHashCache _cache;
    private readonly FileHashService _hashService;
    private readonly List<IDisposable> _disposables = new();

    public FileScanDetectorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"jarvis_det_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _rulesDir = Path.Combine(_tempDir, "rules");
        Directory.CreateDirectory(_rulesDir);
        _paths = new JArvIsPaths(_tempDir);
        _cache = new InMemoryHashCache();
        _hashService = new FileHashService(_cache, NullLogger<FileHashService>.Instance);
    }

    [Fact]
    public void Metadata_MatchesD01Contract()
    {
        var detector = CreateDetector();
        Assert.Equal("D01", detector.ModuleCode);
        Assert.Equal("Analyse de fichiers", detector.Name);
    }

    // ── Handles ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ProcessStarted", true)]
    [InlineData("FileDownloaded", true)]
    [InlineData("ScanRequested", true)]
    [InlineData("FileCreated", true)]
    [InlineData("FileModified", true)]
    [InlineData("NetworkConnection", false)]
    public void Handles_ReturnsExpected_ForKind(string kind, bool expected)
    {
        var detector = CreateDetector();
        var evt = MakeEvent(kind, path: @"C:\test\file.exe");

        Assert.Equal(expected, detector.Handles(evt));
    }

    [Fact]
    public void Handles_ReturnsFalse_ForSystemProcess()
    {
        var detector = CreateDetector();
        var evt = MakeEvent("ProcessStarted", path: @"C:\test\file.exe",
            data: new Dictionary<string, string> { ["IsSystem"] = "true" });

        Assert.False(detector.Handles(evt));
    }

    [Fact]
    public void Handles_ReturnsTrue_ForNonSystemProcess()
    {
        var detector = CreateDetector();
        var evt = MakeEvent("ProcessStarted", path: @"C:\test\file.exe",
            data: new Dictionary<string, string> { ["IsSystem"] = "false" });

        Assert.True(detector.Handles(evt));
    }

    [Theory]
    [InlineData(".exe")]
    [InlineData(".dll")]
    [InlineData(".scr")]
    [InlineData(".com")]
    [InlineData(".msi")]
    [InlineData(".sys")]
    [InlineData(".js")]
    [InlineData(".jse")]
    [InlineData(".vbs")]
    [InlineData(".vbe")]
    [InlineData(".wsf")]
    [InlineData(".ps1")]
    [InlineData(".bat")]
    [InlineData(".cmd")]
    [InlineData(".hta")]
    [InlineData(".jar")]
    [InlineData(".lnk")]
    [InlineData(".iso")]
    public void Handles_ReturnsTrue_ForAllSupportedExtensions_OnFileCreatedAndModified(string ext)
    {
        var detector = CreateDetector();
        Assert.True(detector.Handles(MakeEvent("FileCreated", $@"C:\test\sample{ext}")));
        Assert.True(detector.Handles(MakeEvent("FileModified", $@"C:\test\sample{ext.ToUpperInvariant()}")));
    }

    [Fact]
    public void Handles_ReturnsFalse_ForFileCreated_WithNonScanExtension_AndTrue_ForScanRequested()
    {
        var detector = CreateDetector();
        Assert.False(detector.Handles(MakeEvent("FileCreated", @"C:\test\readme.txt")));
        Assert.True(detector.Handles(MakeEvent("ScanRequested", @"C:\test\readme.txt")));
    }

    // ── Filtrage ────────────────────────────────────────────────────────

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenPathIsNull()
    {
        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var evt = MakeEvent("ScanRequested", path: null);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("chemin absent", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenFileNotFound()
    {
        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var evt = MakeEvent("ScanRequested", path: Path.Combine(_tempDir, "missing.exe"));

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("introuvable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenFileUnderWinDir()
    {
        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var evt = MakeEvent("ScanRequested", path: Path.Combine(winDir, "notepad.exe"));

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("Windows", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_DoesNotIgnore_SiblingFolderWithWinDirPrefix()
    {
        var winDir = Path.TrimEndingDirectorySeparator(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var siblingPath = $"{winDir}Fake\\evil.exe";

        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var evt = MakeEvent("ScanRequested", path: siblingPath);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.DoesNotContain(logger.Messages, m => m.Contains("répertoire Windows", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(logger.Messages, m => m.Contains("introuvable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenFileTooLarge_SimulatedWithoutCreating200MB()
    {
        var tinyFile = Path.Combine(_tempDir, "tiny.exe");
        await File.WriteAllBytesAsync(tinyFile, Encoding.UTF8.GetBytes("abc"));

        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(
            fileLengthProvider: _ => 200L * 1024 * 1024 + 1,
            logger: logger);
        var evt = MakeEvent("ScanRequested", path: tinyFile);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("volumineux", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenFileIsEmpty()
    {
        var emptyFile = Path.Combine(_tempDir, "empty.exe");
        await File.WriteAllBytesAsync(emptyFile, []);

        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var evt = MakeEvent("ScanRequested", path: emptyFile);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("vide", StringComparison.OrdinalIgnoreCase));
    }

    // ── Whitelist & Moteur de règles ────────────────────────────────────

    [Fact]
    public async Task AnalyzeAsync_ReturnsOneTrustFinding_WhenHashInWhitelist_AndDoesNotCallRuleEngine()
    {
        var file = Path.Combine(_tempDir, "trusted.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("abc"));

        const string abcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), $"{abcHash};ABC-Test\n");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{abcHash};Collision\n");

        var spyEngine = new SpyRuleEngine();
        var spyAuthenticode = new FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var detector = CreateDetector(ruleEngine: spyEngine, authenticodeVerifier: spyAuthenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("D01-TRUST-KNOWN-GOOD-HASH", result[0].RuleId);
        Assert.Equal(Severity.Info, result[0].Severity);
        Assert.Equal(1.0, result[0].Confidence);

        // Le moteur de règles NE DOIT PAS être appelé pour un fichier en whitelist
        Assert.Equal(0, spyEngine.ScanFileCalls);
        // Authenticode NE DOIT PAS être appelé non plus
        Assert.Equal(0, spyAuthenticode.VerifyCalls);
    }

    // ── Détection EICAR (Hash + Règle) ──────────────────────────────────

    [Fact]
    public async Task AnalyzeAsync_ProducesKnownBadAndEicarRule_ForEicarTestFile()
    {
        // 1. Préparer la règle D01-RULE-EICAR dans rules/d01
        var rulesD01 = Path.Combine(_rulesDir, "d01");
        Directory.CreateDirectory(rulesD01);
        File.WriteAllText(Path.Combine(rulesD01, "eicar.jvrule.json"), """
        {
          "id": "D01-RULE-EICAR",
          "description": "Fichier de test antivirus EICAR détecté",
          "severity": "Critical",
          "match": "all",
          "patterns": [
            { "type": "ascii", "value": "EICAR-STANDARD-ANTIVIRUS-TEST-FILE" }
          ]
        }
        """);

        // 2. Assembler le contenu à l'exécution à partir de deux moitiés
        var half1 = "EICAR-STANDARD-";
        var half2 = "ANTIVIRUS-TEST-FILE";
        var fileContent = Encoding.ASCII.GetBytes(half1 + half2);
        var file = Path.Combine(_tempDir, "eicar_test.bin");
        await File.WriteAllBytesAsync(file, fileContent);

        // 3. Calculer son hash réel et l'inscrire dans known_bad_hashes.txt
        var realHash = await _hashService.ComputeHashAsync(file);
        Assert.NotNull(realHash);

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{realHash};EICAR-Test-File\n");

        var engine = new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
        engine.LoadRules(rulesD01);

        var detector = CreateDetector(ruleEngine: engine);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        var hashFinding = Assert.Single(result, f => f.RuleId == "D01-HASH-KNOWN-BAD");
        Assert.Equal(Severity.Critical, hashFinding.Severity);
        Assert.Equal(1.0, hashFinding.Confidence);
        Assert.Contains("EICAR-Test-File", hashFinding.Summary);

        var ruleFinding = Assert.Single(result, f => f.RuleId == "D01-RULE-EICAR");
        Assert.Equal(Severity.Critical, ruleFinding.Severity);
        Assert.Equal(0.95, ruleFinding.Confidence);
        Assert.Contains("Règle D01-RULE-EICAR", ruleFinding.Summary);

        // Pas d'autres findings hors emplacement temporaire éventuel (%TEMP% sous AppData\Local\Temp)
        Assert.All(result, f => Assert.True(
            f.RuleId is "D01-HASH-KNOWN-BAD" or "D01-RULE-EICAR" or "D01-HEUR-RISKY-LOCATION",
            $"Finding inattendu : {f.RuleId}"));
    }

    // ── Délai de grâce 5 minutes & robustesse ───────────────────────────

    [Fact]
    public async Task AnalyzeAsync_SkipsSamePathAndHashForFiveMinutes_ThenAllowsRescan()
    {
        var file = Path.Combine(_tempDir, "cooldown.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("abc"));

        const string abcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{abcHash};Cooldown-Threat\n");

        var clock = new AdjustableTimeProvider(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var detector = CreateDetector(timeProvider: clock);

        var first = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Contains(first, f => f.RuleId == "D01-HASH-KNOWN-BAD");

        clock.Advance(TimeSpan.FromMinutes(4));
        var withinCooldown = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Empty(withinCooldown);

        clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        var afterCooldown = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Contains(afterCooldown, f => f.RuleId == "D01-HASH-KNOWN-BAD");
    }

    [Fact]
    public async Task AnalyzeAsync_NeverThrows_WhenDependencyFails()
    {
        var file = Path.Combine(_tempDir, "boom.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("abc"));

        var logger = new RecordingLogger<FileScanDetector>();
        var whitelist = new ThrowingWhitelist();
        var knownBad = new KnownBadHashStore(_paths, NullLogger<KnownBadHashStore>.Instance);
        var ruleEngine = new ThrowingRuleEngine();
        _disposables.Add(knownBad);

        var detector = new FileScanDetector(
            _hashService,
            whitelist,
            knownBad,
            ruleEngine,
            new PeAnalyzer(NullLogger<PeAnalyzer>.Instance),
            new FakeAuthenticodeVerifier(new SignatureInfo(false, null)),
            new FakeMotwReader(false),
            logger);
        _disposables.Add(detector);

        var result = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("Erreur inattendue", StringComparison.OrdinalIgnoreCase));
    }

    // ── Heuristiques T14 : signature Authenticode ───────────────────────

    [Fact]
    public async Task AnalyzeAsync_MsSigned_ProducesTrustMsSigned_NotUnsigned()
    {
        // Copier une vraie DLL PE pour que StartsWithMz renvoie true
        var runtimeDll = typeof(object).Assembly.Location;
        var file = Path.Combine(_tempDir, "ms_signed.dll");
        File.Copy(runtimeDll, file);

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var authenticode = new FakeAuthenticodeVerifier(new SignatureInfo(true, "Microsoft"));
        var detector = CreateDetector(authenticodeVerifier: authenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Contains(result, f => f.RuleId == "D01-TRUST-MS-SIGNED");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-UNSIGNED");
    }

    [Fact]
    public async Task AnalyzeAsync_UnsignedPe_ProducesUnsigned()
    {
        var runtimeDll = typeof(object).Assembly.Location;
        var file = Path.Combine(_tempDir, "unsigned.dll");
        File.Copy(runtimeDll, file);

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var authenticode = new FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var detector = CreateDetector(authenticodeVerifier: authenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Contains(result, f => f.RuleId == "D01-HEUR-UNSIGNED");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-TRUST-MS-SIGNED");
    }

    [Fact]
    public async Task AnalyzeAsync_SignedByOtherPublisher_NeitherMsSignedNorUnsigned()
    {
        var runtimeDll = typeof(object).Assembly.Location;
        var file = Path.Combine(_tempDir, "other_signed.dll");
        File.Copy(runtimeDll, file);

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var authenticode = new FakeAuthenticodeVerifier(new SignatureInfo(true, "Contoso Ltd"));
        var detector = CreateDetector(authenticodeVerifier: authenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.DoesNotContain(result, f => f.RuleId == "D01-TRUST-MS-SIGNED");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-UNSIGNED");
    }

    [Fact]
    public async Task AnalyzeAsync_NonPeFile_NoPeAnalysisNorSignatureCheck()
    {
        var file = Path.Combine(_tempDir, "script.bat");
        // Contient 3 chaînes d'API suspectes mais n'est pas un PE : PeAnalyzer ne doit pas s'exécuter
        await File.WriteAllTextAsync(file, "VirtualAllocEx WriteProcessMemory CreateRemoteThread");

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var authenticode = new FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var detector = CreateDetector(authenticodeVerifier: authenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        // Pas de PE → pas de UNSIGNED, pas de MS-SIGNED, pas de PE findings
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-UNSIGNED");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-TRUST-MS-SIGNED");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-HIGH-ENTROPY");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-PACKER");
        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-SUSPICIOUS-APIS");
        Assert.Equal(0, authenticode.VerifyCalls);
    }

    [Fact]
    public async Task AnalyzeAsync_TruncatedMzFile_NotValidPe_SkipsSignatureCheck()
    {
        var file = Path.Combine(_tempDir, "fake_mz.exe");
        await File.WriteAllTextAsync(file, "MZ not a valid PE file");

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var authenticode = new FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var detector = CreateDetector(authenticodeVerifier: authenticode);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.DoesNotContain(result, f => f.RuleId == "D01-HEUR-UNSIGNED");
        Assert.Equal(0, authenticode.VerifyCalls);
    }

    [Fact]
    public async Task AnalyzeAsync_FromInternetAndRiskyLocation_ProducesBothLowFindings()
    {
        var downloadsDir = Path.Combine(_tempDir, "Downloads");
        Directory.CreateDirectory(downloadsDir);
        var file = Path.Combine(downloadsDir, "payload.ps1");
        await File.WriteAllTextAsync(file, "Write-Host 'hello'");

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var detector = CreateDetector(motwReader: new FakeMotwReader(true));
        var result = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);

        Assert.Contains(result, f => f.RuleId == "D01-HEUR-FROM-INTERNET" && f.Severity == Severity.Low && f.Confidence == 0.3);
        Assert.Contains(result, f => f.RuleId == "D01-HEUR-RISKY-LOCATION" && f.Severity == Severity.Low && f.Confidence == 0.3);
    }

    [Fact]
    public async Task AnalyzeAsync_MoreThanTenFindings_TruncatesKeepingHighestSeverity()
    {
        var file = Path.Combine(_tempDir, "many_rules.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("MATCH-ALL-RULES"));

        var rulesD01 = Path.Combine(_rulesDir, "d01");
        Directory.CreateDirectory(rulesD01);

        // Créer 10 règles Info et 2 règles High
        for (var i = 0; i < 10; i++)
        {
            File.WriteAllText(Path.Combine(rulesD01, $"info_{i:D2}.jvrule.json"), $$"""
            {
              "id": "D01-TEST-INFO-{{i:D2}}",
              "description": "Info {{i}}",
              "severity": "Info",
              "match": "all",
              "patterns": [ { "type": "ascii", "value": "MATCH-ALL-RULES" } ]
            }
            """);
        }
        for (var i = 0; i < 2; i++)
        {
            File.WriteAllText(Path.Combine(rulesD01, $"high_{i:D2}.jvrule.json"), $$"""
            {
              "id": "D01-TEST-HIGH-{{i:D2}}",
              "description": "High {{i}}",
              "severity": "High",
              "match": "all",
              "patterns": [ { "type": "ascii", "value": "MATCH-ALL-RULES" } ]
            }
            """);
        }

        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), "");

        var engine = new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
        engine.LoadRules(rulesD01);

        var detector = CreateDetector(ruleEngine: engine, motwReader: new FakeMotwReader(true));
        var result = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);

        Assert.Equal(10, result.Count);
        Assert.Contains(result, f => f.RuleId == "D01-TEST-HIGH-00");
        Assert.Contains(result, f => f.RuleId == "D01-TEST-HIGH-01");
        Assert.Contains(result, f => f.RuleId == "D01-HEUR-FROM-INTERNET");
    }

    // ── Utilitaires ────────────────────────────────────────────────────

    private FileScanDetector CreateDetector(
        IRuleEngine? ruleEngine = null,
        IAuthenticodeVerifier? authenticodeVerifier = null,
        IMotwReader? motwReader = null,
        Func<string, long>? fileLengthProvider = null,
        TimeProvider? timeProvider = null,
        ILogger<FileScanDetector>? logger = null)
    {
        var whitelist = new InMemoryWhitelist(_paths, NullLogger<InMemoryWhitelist>.Instance);
        var knownBad = new KnownBadHashStore(_paths, NullLogger<KnownBadHashStore>.Instance);
        var engine = ruleEngine ?? new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
        var peAnalyzer = new PeAnalyzer(NullLogger<PeAnalyzer>.Instance);
        var authVerifier = authenticodeVerifier ?? new FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var motw = motwReader ?? new FakeMotwReader(false);
        var detector = new FileScanDetector(
            _hashService,
            whitelist,
            knownBad,
            engine,
            peAnalyzer,
            authVerifier,
            motw,
            logger ?? NullLogger<FileScanDetector>.Instance,
            fileLengthProvider,
            timeProvider);
        _disposables.Add(knownBad);
        _disposables.Add(detector);
        return detector;
    }

    private static SecurityEvent MakeEvent(
        string kind,
        string? path,
        Dictionary<string, string>? data = null)
    {
        return new SecurityEvent(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "Test.D01",
            kind,
            ProcessId: null,
            Path: path,
            Sha256: null,
            Data: data ?? new Dictionary<string, string>());
    }

    public void Dispose()
    {
        foreach (var d in _disposables)
            d.Dispose();
        try { Directory.Delete(_tempDir, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class ThrowingWhitelist : IWhitelist
    {
        public bool Contains(string sha256) => throw new InvalidOperationException("panne simulée");
    }

    private sealed class ThrowingRuleEngine : IRuleEngine
    {
        public void LoadRules(string folder) { }
        public IReadOnlyList<RuleMatch> ScanFile(string path) => throw new InvalidOperationException("panne règle simulée");
        public IReadOnlyList<RuleMatch> ScanBytes(ReadOnlyMemory<byte> data) => throw new InvalidOperationException("panne règle simulée");
    }

    private sealed class SpyRuleEngine : IRuleEngine
    {
        public int ScanFileCalls;
        public void LoadRules(string folder) { }
        public IReadOnlyList<RuleMatch> ScanFile(string path)
        {
            Interlocked.Increment(ref ScanFileCalls);
            return [];
        }
        public IReadOnlyList<RuleMatch> ScanBytes(ReadOnlyMemory<byte> data) => [];
    }

    internal sealed class FakeAuthenticodeVerifier : IAuthenticodeVerifier
    {
        private readonly SignatureInfo _result;
        public int VerifyCalls;

        public FakeAuthenticodeVerifier(SignatureInfo result) => _result = result;

        public SignatureInfo Verify(string filePath)
        {
            Interlocked.Increment(ref VerifyCalls);
            return _result;
        }
    }

    internal sealed class FakeMotwReader : IMotwReader
    {
        private readonly bool _result;
        public FakeMotwReader(bool result) => _result = result;
        public bool IsFromInternet(string filePath) => _result;
    }

    private sealed class AdjustableTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;
        public AdjustableTimeProvider(DateTimeOffset start) => _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
