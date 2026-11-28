using System.Text;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01;
using JArvIs.Detection.D01.Hashing;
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
        // Un dossier commençant par le nom du dossier Windows (ex. WindowsFake) ne doit PAS être exclu.
        var winDir = Path.TrimEndingDirectorySeparator(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var siblingPath = $"{winDir}Fake\\evil.exe";

        var logger = new RecordingLogger<FileScanDetector>();
        var detector = CreateDetector(logger: logger);
        var evt = MakeEvent("ScanRequested", path: siblingPath);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Empty(result);
        // Il doit atteindre l'étape « introuvable », et NON « répertoire Windows ».
        Assert.DoesNotContain(logger.Messages, m => m.Contains("répertoire Windows", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(logger.Messages, m => m.Contains("introuvable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsEmptyAndLogs_WhenFileTooLarge_SimulatedWithoutCreating200MB()
    {
        // Fichier minuscule sur disque (3 octets) mais taille simulée > 200 Mo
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

    // ── Whitelist & Hash dangereux ──────────────────────────────────────

    [Fact]
    public async Task AnalyzeAsync_ReturnsOneTrustFinding_WhenHashInWhitelist()
    {
        var file = Path.Combine(_tempDir, "trusted.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("abc"));

        const string abcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), $"{abcHash};ABC-Test\n");
        // Même si ce hash était dans known_bad, la whitelist doit retourner UN seul finding de confiance.
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{abcHash};Collision\n");

        var detector = CreateDetector();
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("D01-TRUST-KNOWN-GOOD-HASH", result[0].RuleId);
        Assert.Equal(Severity.Info, result[0].Severity);
        Assert.Equal(1.0, result[0].Confidence);
    }

    [Fact]
    public async Task AnalyzeAsync_ReturnsKnownBadFinding_WhenHashIsDangerous()
    {
        // Note : on utilise un contenu inoffensif dont le SHA-256 est inscrit dans le fichier
        // known_bad_hashes.txt temporaire, afin de ne pas déclencher l'antivirus hôte sur disque.
        var file = Path.Combine(_tempDir, "malicious.exe");
        await File.WriteAllBytesAsync(file, Encoding.UTF8.GetBytes("abc"));

        const string abcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), "");
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{abcHash};Simulated-Threat\n");

        var detector = CreateDetector();
        var evt = MakeEvent("ScanRequested", path: file);

        var result = await detector.AnalyzeAsync(evt, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("D01-HASH-KNOWN-BAD", result[0].RuleId);
        Assert.Equal(Severity.Critical, result[0].Severity);
        Assert.Equal(1.0, result[0].Confidence);
        Assert.Contains("Simulated-Threat", result[0].Summary);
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

        // 1ère analyse à t = 0 -> détecté
        var first = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Single(first);

        // 2ème analyse à t + 4 min -> ignoré (même chemin + même hash)
        clock.Advance(TimeSpan.FromMinutes(4));
        var withinCooldown = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);
        Assert.Empty(withinCooldown);

        // 3ème analyse à t + 5 min 1 s -> réanalysé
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
        _disposables.Add(knownBad);

        var detector = new FileScanDetector(
            _hashService,
            whitelist,
            knownBad,
            logger);
        _disposables.Add(detector);

        var result = await detector.AnalyzeAsync(MakeEvent("ScanRequested", file), CancellationToken.None);

        Assert.Empty(result);
        Assert.Contains(logger.Messages, m => m.Contains("Erreur inattendue", StringComparison.OrdinalIgnoreCase));
    }

    // ── Utilitaires ────────────────────────────────────────────────────

    private FileScanDetector CreateDetector(
        Func<string, long>? fileLengthProvider = null,
        TimeProvider? timeProvider = null,
        ILogger<FileScanDetector>? logger = null)
    {
        var whitelist = new InMemoryWhitelist(_paths, NullLogger<InMemoryWhitelist>.Instance);
        var knownBad = new KnownBadHashStore(_paths, NullLogger<KnownBadHashStore>.Instance);
        var detector = new FileScanDetector(
            _hashService,
            whitelist,
            knownBad,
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
