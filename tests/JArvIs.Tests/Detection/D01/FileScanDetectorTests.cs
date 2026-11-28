using System.Text;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01;
using JArvIs.Detection.D01.Hashing;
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
        var detector = CreateDetector(ruleEngine: spyEngine);
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("D01-TRUST-KNOWN-GOOD-HASH", result[0].RuleId);
        Assert.Equal(Severity.Info, result[0].Severity);
        Assert.Equal(1.0, result[0].Confidence);

        // Le moteur de règles NE DOIT PAS être appelé pour un fichier en whitelist
        Assert.Equal(0, spyEngine.ScanFileCalls);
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

        Assert.Equal(2, result.Count);

        var hashFinding = Assert.Single(result, f => f.RuleId == "D01-HASH-KNOWN-BAD");
        Assert.Equal(Severity.Critical, hashFinding.Severity);
        Assert.Equal(1.0, hashFinding.Confidence);
        Assert.Contains("EICAR-Test-File", hashFinding.Summary);

        var ruleFinding = Assert.Single(result, f => f.RuleId == "D01-RULE-EICAR");
        Assert.Equal(Severity.Critical, ruleFinding.Severity);
        Assert.Equal(0.95, ruleFinding.Confidence);
        Assert.Contains("Règle D01-RULE-EICAR", ruleFinding.Summary);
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
        Assert.Single(first);

        clock.Advance(TimeSpan.FromMinutes(4));
        var withinCooldown = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Empty(withinCooldown);

        clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        var afterCooldown = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Single(afterCooldown);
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
            logger);
        _disposables.Add(detector);

        var result = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("Erreur inattendue", StringComparison.OrdinalIgnoreCase));
    }

    // ── Utilitaires ────────────────────────────────────────────────────

    private FileScanDetector CreateDetector(
        IRuleEngine? ruleEngine = null,
        Func<string, long>? fileLengthProvider = null,
        TimeProvider? timeProvider = null,
        ILogger<FileScanDetector>? logger = null)
    {
        var whitelist = new InMemoryWhitelist(_paths, NullLogger<InMemoryWhitelist>.Instance);
        var knownBad = new KnownBadHashStore(_paths, NullLogger<KnownBadHashStore>.Instance);
        var engine = ruleEngine ?? new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
        var detector = new FileScanDetector(
            _hashService,
            whitelist,
            knownBad,
            engine,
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
