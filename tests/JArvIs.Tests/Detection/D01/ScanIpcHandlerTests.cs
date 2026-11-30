using System.Text;
using System.Text.Json;
using JArvIs.Core;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D01;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Heuristics;
using JArvIs.Detection.D01.Rules;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D01;

public sealed class ScanIpcHandlerTests : IDisposable
{
    private readonly string _safeRootDir;
    private readonly string _scanFilesDir;
    private readonly string _rulesDir;
    private readonly JArvIsPaths _paths;
    private readonly InMemoryHashCache _cache;
    private readonly FileHashService _hashService;
    private readonly List<IDisposable> _disposables = new();

    public ScanIpcHandlerTests()
    {
        // Utiliser AppContext.BaseDirectory pour ne pas déclencher D01-HEUR-RISKY-LOCATION (\AppData\Local\Temp\)
        _safeRootDir = Path.Combine(AppContext.BaseDirectory, $"jarvis_ipc_{Guid.NewGuid():N}");
        _scanFilesDir = Path.Combine(_safeRootDir, "files");
        _rulesDir = Path.Combine(_safeRootDir, "rules");
        Directory.CreateDirectory(_scanFilesDir);
        Directory.CreateDirectory(_rulesDir);
        File.WriteAllText(Path.Combine(_rulesDir, "known_good_hashes.txt"), string.Empty);
        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), string.Empty);

        _paths = new JArvIsPaths(_safeRootDir);
        _cache = new InMemoryHashCache();
        _hashService = new FileHashService(_cache, NullLogger<FileHashService>.Instance);
    }

    [Fact]
    public void Metadata_DeclaresScanPath_AndDoesNotRequireAdmin()
    {
        var (handler, _) = CreateHandler();

        Assert.Contains("ScanPath", handler.MessageTypes);
        Assert.False(handler.RequiresAdmin("ScanPath"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relative/file.exe")]
    [InlineData("mon_fichier.txt")]
    public async Task HandleAsync_EmptyOrRelativePath_ReturnsInvalidPath(string invalidPath)
    {
        var (handler, _) = CreateHandler();
        var payload = SerializePayload(new { path = invalidPath });

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("invalid_path", response.Verdict);
        Assert.Null(response.Sha256);
        Assert.Empty(response.Findings);
    }

    [Fact]
    public async Task HandleAsync_MissingFile_ReturnsInvalidPath()
    {
        var (handler, _) = CreateHandler();
        var missingFile = Path.Combine(_scanFilesDir, "introuvable.exe");
        var payload = SerializePayload(new { Path = missingFile });

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("invalid_path", response.Verdict);
        Assert.Null(response.Sha256);
        Assert.Empty(response.Findings);
    }

    [Fact]
    public async Task HandleAsync_PayloadDeserialize_IsCaseInsensitive()
    {
        var file = Path.Combine(_scanFilesDir, "banal.txt");
        await File.WriteAllTextAsync(file, "contenu inoffensif");

        var (handler, _) = CreateHandler();
        var payload = JsonDocument.Parse(JsonSerializer.Serialize(new { PATH = file })).RootElement;

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("clean", response.Verdict);
        Assert.NotNull(response.Sha256);
    }

    [Fact]
    public async Task HandleAsync_EicarTestFile_ReturnsMalicious_WithKnownBadHash()
    {
        // Assembler la chaîne de test à l'exécution à partir de deux moitiés
        var half1 = "EICAR-STANDARD-";
        var half2 = "ANTIVIRUS-TEST-FILE";
        var file = Path.Combine(_scanFilesDir, "eicar_test.bin");
        await File.WriteAllBytesAsync(file, Encoding.ASCII.GetBytes(half1 + half2));

        var expectedHash = await _hashService.ComputeHashAsync(file);
        Assert.NotNull(expectedHash);

        File.WriteAllText(Path.Combine(_rulesDir, "known_bad_hashes.txt"), $"{expectedHash};EICAR-Test-File\n");

        var (handler, _) = CreateHandler();
        var payload = SerializePayload(new ScanPathRequest(file));

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("malicious", response.Verdict);
        Assert.Equal(expectedHash, response.Sha256);
        Assert.Contains(response.Findings, f => f.RuleId == "D01-HASH-KNOWN-BAD" && f.Severity == "Critical");
    }

    [Fact]
    public async Task HandleAsync_BanalFile_ReturnsClean_AndUsesHashCache()
    {
        var file = Path.Combine(_scanFilesDir, "notes.txt");
        await File.WriteAllTextAsync(file, "Ceci est un fichier texte banal.");

        var countingCache = new CountingHashCache(_cache);
        var hashService = new FileHashService(countingCache, NullLogger<FileHashService>.Instance);
        var (handler, _) = CreateHandler(hashService: hashService);
        var payload = SerializePayload(new ScanPathRequest(file));

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("clean", response.Verdict);
        Assert.NotNull(response.Sha256);
        Assert.Empty(response.Findings);
        // Premier calcul dans FileScanDetector -> miss + Set ; lecture dans ScanIpcHandler -> hit sans recalcul
        Assert.Equal(1, countingCache.Sets);
        Assert.True(countingCache.Hits >= 1);
    }

    [Fact]
    public async Task HandleAsync_SimulatedMicrosoftSignedPe_ReturnsTrusted()
    {
        var runtimeDll = typeof(object).Assembly.Location;
        var file = Path.Combine(_scanFilesDir, "signed_ms.dll");
        File.Copy(runtimeDll, file);

        var auth = new FileScanDetectorTests.FakeAuthenticodeVerifier(new SignatureInfo(true, "Microsoft"));
        var (handler, _) = CreateHandler(authenticodeVerifier: auth);
        var payload = SerializePayload(new ScanPathRequest(file));

        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("trusted", response.Verdict);
        Assert.Contains(response.Findings, f => f.RuleId == "D01-TRUST-MS-SIGNED");
    }

    [Fact]
    public async Task HandleAsync_DoesNotPublishAnyEventOrFindingToEventBus()
    {
        var file = Path.Combine(_scanFilesDir, "bus_isolation.txt");
        await File.WriteAllTextAsync(file, "abc");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddJArvIsCore();
        services.AddJArvIsD01();

        using var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<EventBus>();
        var handler = Assert.IsType<ScanIpcHandler>(
            Assert.Single(provider.GetServices<IIpcHandler>(), h => h is ScanIpcHandler));

        var payload = SerializePayload(new ScanPathRequest(file));
        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("clean", response.Verdict);
        Assert.False(bus.Events.Reader.TryRead(out _));
        Assert.False(bus.Findings.Reader.TryRead(out _));
    }

    [Fact]
    public async Task HandleAsync_DetectorThrowsException_ReturnsErrorVerdict_NoExceptionPropagated()
    {
        var file = Path.Combine(_scanFilesDir, "boom.txt");
        await File.WriteAllTextAsync(file, "abc");

        var logger = new RecordingLogger<ScanIpcHandler>();
        var handler = new ScanIpcHandler(new ThrowingDetector(), _hashService, logger);
        _disposables.Add(handler);

        var payload = SerializePayload(new ScanPathRequest(file));
        var result = await handler.HandleAsync("ScanPath", payload, CancellationToken.None);

        var response = Assert.IsType<ScanPathResponse>(result);
        Assert.Equal("error", response.Verdict);
        Assert.Null(response.Sha256);
        Assert.Empty(response.Findings);
        Assert.NotEmpty(logger.Messages);
    }

    [Fact]
    public async Task HandleAsync_ConcurrentCalls_SecondWaitsForFirst()
    {
        var file1 = Path.Combine(_scanFilesDir, "first.txt");
        var file2 = Path.Combine(_scanFilesDir, "second.txt");
        await File.WriteAllTextAsync(file1, "one");
        await File.WriteAllTextAsync(file2, "two");

        var blockingDetector = new BlockingSequentialDetector();
        var handler = new ScanIpcHandler(
            blockingDetector,
            _hashService,
            NullLogger<ScanIpcHandler>.Instance);
        _disposables.Add(handler);

        var task1 = handler.HandleAsync("ScanPath", SerializePayload(new ScanPathRequest(file1)), CancellationToken.None);
        await blockingDetector.FirstEntered.Task;

        var task2 = handler.HandleAsync("ScanPath", SerializePayload(new ScanPathRequest(file2)), CancellationToken.None);
        await Task.Delay(80);

        Assert.False(task2.IsCompleted);
        Assert.Equal(1, blockingDetector.MaxConcurrent);
        Assert.Equal(1, blockingDetector.TotalCalls);

        blockingDetector.ReleaseFirst.SetResult();
        var results = await Task.WhenAll(task1, task2);

        Assert.Equal(1, blockingDetector.MaxConcurrent);
        Assert.Equal(2, blockingDetector.TotalCalls);
        Assert.All(results, r => Assert.Equal("clean", Assert.IsType<ScanPathResponse>(r).Verdict));
    }

    private (ScanIpcHandler Handler, FileScanDetector Detector) CreateHandler(
        FileHashService? hashService = null,
        IAuthenticodeVerifier? authenticodeVerifier = null)
    {
        var effectiveHashService = hashService ?? _hashService;
        var whitelist = new InMemoryWhitelist(_paths, NullLogger<InMemoryWhitelist>.Instance);
        var knownBad = new KnownBadHashStore(_paths, NullLogger<KnownBadHashStore>.Instance);
        var ruleEngine = new SimpleRuleEngine(NullLogger<SimpleRuleEngine>.Instance);
        var peAnalyzer = new PeAnalyzer(NullLogger<PeAnalyzer>.Instance);
        var auth = authenticodeVerifier ?? new FileScanDetectorTests.FakeAuthenticodeVerifier(new SignatureInfo(false, null));
        var motw = new FileScanDetectorTests.FakeMotwReader(false);

        var detector = new FileScanDetector(
            effectiveHashService,
            whitelist,
            knownBad,
            ruleEngine,
            peAnalyzer,
            auth,
            motw,
            NullLogger<FileScanDetector>.Instance);

        var handler = new ScanIpcHandler(
            detector,
            effectiveHashService,
            NullLogger<ScanIpcHandler>.Instance);

        _disposables.Add(knownBad);
        _disposables.Add(detector);
        _disposables.Add(handler);
        return (handler, detector);
    }

    private static JsonElement SerializePayload<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, IpcJson.Options);
        return JsonDocument.Parse(json).RootElement;
    }

    public void Dispose()
    {
        foreach (var d in _disposables)
            d.Dispose();
        try { Directory.Delete(_safeRootDir, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class CountingHashCache : IHashCache
    {
        private readonly IHashCache _inner;
        public int Hits;
        public int Sets;

        public CountingHashCache(IHashCache inner) => _inner = inner;

        public string? TryGet(string path, long size, DateTime lastWriteUtc)
        {
            var result = _inner.TryGet(path, size, lastWriteUtc);
            if (result is not null)
                Interlocked.Increment(ref Hits);
            return result;
        }

        public void Set(string path, long size, DateTime lastWriteUtc, string sha256)
        {
            Interlocked.Increment(ref Sets);
            _inner.Set(path, size, lastWriteUtc, sha256);
        }
    }

    private sealed class ThrowingDetector : IDetector
    {
        public string Name => "Throwing";
        public string ModuleCode => "D01";
        public bool Handles(SecurityEvent securityEvent) => true;
        public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct) =>
            throw new InvalidOperationException("panne simulée du détecteur");
    }

    private sealed class BlockingSequentialDetector : IDetector
    {
        private int _currentConcurrent;
        private int _maxConcurrent;
        private int _totalCalls;

        public TaskCompletionSource FirstEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);
        public int TotalCalls => Volatile.Read(ref _totalCalls);

        public string Name => "Blocking";
        public string ModuleCode => "D01";
        public bool Handles(SecurityEvent securityEvent) => true;

        public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
        {
            var concurrent = Interlocked.Increment(ref _currentConcurrent);
            int observed;
            do
            {
                observed = Volatile.Read(ref _maxConcurrent);
                if (concurrent <= observed)
                    break;
            }
            while (Interlocked.CompareExchange(ref _maxConcurrent, concurrent, observed) != observed);

            var callNum = Interlocked.Increment(ref _totalCalls);
            try
            {
                if (callNum == 1)
                {
                    FirstEntered.TrySetResult();
                    await ReleaseFirst.Task.WaitAsync(ct);
                }
                return [];
            }
            finally
            {
                Interlocked.Decrement(ref _currentConcurrent);
            }
        }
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
