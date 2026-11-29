using System.Net;
using System.Security.Cryptography;
using System.Text;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D09;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D09;

public sealed class ThreatIntelDetectorTests : IDisposable
{
    private const string TestApiKey = "SECRET_D09_DETECTOR_KEY_42";

    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;
    private readonly TempDatabase _tempDb;

    public ThreatIntelDetectorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_d09_det_{Guid.NewGuid():N}");
        _paths = new JArvIsPaths(_tempRoot);
        Directory.CreateDirectory(Path.Combine(_paths.Rules, "intel"));
        Directory.CreateDirectory(_paths.Db);
        _tempDb = new TempDatabase();
        new Migrator(_tempDb.Db).MigrateAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    private static string BuildStatsJson(int malicious, int suspicious, int harmless, int undetected) => $$"""
        {
          "data": {
            "attributes": {
              "last_analysis_stats": {
                "malicious": {{malicious}},
                "suspicious": {{suspicious}},
                "harmless": {{harmless}},
                "undetected": {{undetected}}
              }
            }
          }
        }
        """;

    private ThreatIntelDetector CreateDetector(
        FakeHttpHandler handler,
        string? apiKey = TestApiKey,
        TimeProvider? timeProvider = null,
        string badIpsContent = "203.0.113.50\n",
        CapturingLogger<ThreatIntelDetector>? detectorLogger = null,
        CapturingLogger<VirusTotalClient>? vtLogger = null)
    {
        File.WriteAllText(Path.Combine(_paths.Rules, "intel", "bad-ips.txt"), badIpsContent);
        var lists = new IntelLists(_paths, NullLogger<IntelLists>.Instance);
        var limiter = new RateLimiter(4, 500, timeProvider);
        var vtClient = new VirusTotalClient(
            new HttpClient(handler),
            limiter,
            (Microsoft.Extensions.Logging.ILogger<VirusTotalClient>?)vtLogger ?? NullLogger<VirusTotalClient>.Instance,
            () => apiKey,
            enabled: true,
            timeProvider);
        var cache = new SqliteIntelCache(_tempDb.Db, NullLogger<SqliteIntelCache>.Instance, timeProvider);
        var hashService = new FileHashService(new InMemoryHashCache(), NullLogger<FileHashService>.Instance);

        return new ThreatIntelDetector(
            hashService,
            lists,
            vtClient,
            cache,
            (Microsoft.Extensions.Logging.ILogger<ThreatIntelDetector>?)detectorLogger ?? NullLogger<ThreatIntelDetector>.Instance);
    }

    private string WriteSampleFile(string content, out string sha256)
    {
        var filePath = Path.Combine(_tempRoot, $"sample_{Guid.NewGuid():N}.bin");
        var bytes = Encoding.UTF8.GetBytes(content);
        File.WriteAllBytes(filePath, bytes);
        sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return filePath;
    }

    private static SecurityEvent MakeEvent(
        string kind,
        string? path = null,
        int? pid = 1234,
        Dictionary<string, string>? data = null) =>
        new(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "Test.Source",
            kind,
            pid,
            path,
            Sha256: null,
            data ?? new Dictionary<string, string>());

    [Theory]
    [InlineData("ProcessStarted", true)]
    [InlineData("FileDownloaded", true)]
    [InlineData("ScanRequested", true)]
    [InlineData("ConnectionOpened", true)]
    [InlineData("FileCreated", false)]
    [InlineData("FileModified", false)]
    [InlineData("PortListening", false)]
    [InlineData("RegistrySet", false)]
    public void Handles_IsTrueOnlyForFourConfiguredKinds(string kind, bool expected)
    {
        var detector = CreateDetector(FakeHttpHandler.WithStatus(HttpStatusCode.NotFound));
        Assert.Equal("D09", detector.ModuleCode);
        Assert.Equal("Réputation", detector.Name);

        var ev = MakeEvent(kind, path: @"C:\Temp\app.exe", data: new Dictionary<string, string> { ["IsSystem"] = "false" });
        Assert.Equal(expected, detector.Handles(ev));
    }

    [Fact]
    public async Task ProcessStarted_SystemProcess_IsIgnored()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(12, 0, 10, 40));
        var detector = CreateDetector(handler);
        var samplePath = WriteSampleFile("system-binary", out _);

        var evFlag = MakeEvent("ProcessStarted", path: samplePath, data: new Dictionary<string, string> { ["IsSystem"] = "true" });
        var evPid4 = MakeEvent("ProcessStarted", path: samplePath, pid: 4);
        var evWindir = MakeEvent("ProcessStarted", path: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe"));

        Assert.False(detector.Handles(evFlag));
        Assert.False(detector.Handles(evPid4));
        Assert.False(detector.Handles(evWindir));
        Assert.Empty(await detector.AnalyzeAsync(evFlag, CancellationToken.None));
        Assert.Empty(await detector.AnalyzeAsync(evPid4, CancellationToken.None));
        Assert.Empty(await detector.AnalyzeAsync(evWindir, CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(0, 0, 15, 20, "D09-REP-CLEAN", Severity.Info, 1.0)]
    [InlineData(2, 0, 20, 40, "D09-REP-SUSPICIOUS", Severity.Medium, 0.5)]
    [InlineData(12, 0, 10, 40, "D09-REP-BAD-HASH", Severity.High, 0.9)]
    public async Task AnalyzeAsync_MapsOnlineFileStatsToExpectedFinding(
        int malicious, int suspicious, int harmless, int undetected,
        string expectedRule, Severity expectedSeverity, double expectedConfidence)
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(malicious, suspicious, harmless, undetected));
        var detector = CreateDetector(handler);
        var filePath = WriteSampleFile($"payload-{expectedRule}", out var expectedHash);
        var ev = MakeEvent("ScanRequested", path: filePath);

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        var finding = Assert.Single(findings);
        Assert.Equal(ev.Id, finding.EventId);
        Assert.Equal(expectedRule, finding.RuleId);
        Assert.Equal(expectedSeverity, finding.Severity);
        Assert.Equal(expectedConfidence, finding.Confidence);
        Assert.Single(handler.RequestUris);
        Assert.EndsWith(expectedHash, handler.RequestUris[0]!.AbsolutePath, StringComparison.Ordinal);
        Assert.Null(handler.RequestBodies[0]); // Jamais le contenu du fichier envoyé
    }

    [Fact]
    public async Task AnalyzeAsync_Http404_ReturnsUnknownFinding_AndCacheAvoidsSecondCall()
    {
        var time = new FakeTimeProvider();
        var handler = FakeHttpHandler.WithStatus(HttpStatusCode.NotFound);
        var detector = CreateDetector(handler, timeProvider: time);
        var filePath = WriteSampleFile("brand-new-file", out _);

        var ev1 = MakeEvent("FileDownloaded", path: filePath);
        var findings1 = await detector.AnalyzeAsync(ev1, CancellationToken.None);
        var f1 = Assert.Single(findings1);
        Assert.Equal("D09-REP-UNKNOWN", f1.RuleId);
        Assert.Equal(Severity.Low, f1.Severity);
        Assert.Equal(0.3, f1.Confidence);
        Assert.Single(handler.Requests);

        // Second appel dans l'heure : servi par le cache sans nouvel appel HTTP
        var ev2 = MakeEvent("FileDownloaded", path: filePath);
        var findings2 = await detector.AnalyzeAsync(ev2, CancellationToken.None);
        Assert.Equal("D09-REP-UNKNOWN", Assert.Single(findings2).RuleId);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_PrivateIp_NeverSendsHttpRequest()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(10, 0, 10, 10));
        var detector = CreateDetector(handler, badIpsContent: "");

        foreach (var privateIp in new[] { "192.168.1.50", "10.0.0.2", "172.16.5.4", "127.0.0.1", "169.254.1.1" })
        {
            var ev = MakeEvent("ConnectionOpened", data: new Dictionary<string, string>
            {
                ["RemoteAddress"] = privateIp,
                ["ImagePath"] = @"C:\Temp\client.exe"
            });

            var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);
            Assert.Empty(findings);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_WithoutApiKey_StillFlags203011350FromLocalList()
    {
        var handler = FakeHttpHandler.WithStatus(HttpStatusCode.OK);
        var detector = CreateDetector(handler, apiKey: null);
        var ev = MakeEvent("ConnectionOpened", data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "203.0.113.50",
            ["ImagePath"] = @"C:\Users\Test\Downloads\client.exe"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        var finding = Assert.Single(findings);
        Assert.Equal(ev.Id, finding.EventId);
        Assert.Equal("D09-REP-BAD-IP", finding.RuleId);
        Assert.Equal(Severity.High, finding.Severity);
        Assert.Equal(0.9, finding.Confidence);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_ProgramFilesProcess_DoesNotQueryOnlineService()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(5, 0, 10, 40));
        var detector = CreateDetector(handler, badIpsContent: "");
        var programFilesExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Contoso",
            "updater.exe");

        var ev = MakeEvent("ConnectionOpened", path: programFilesExe, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "8.8.8.8",
            ["ImagePath"] = programFilesExe
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        Assert.Empty(findings);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_OnlineThreeMalicious_ProducesBadIpFinding()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(3, 0, 20, 40));
        var detector = CreateDetector(handler, badIpsContent: "");
        var ev = MakeEvent("ConnectionOpened", data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "1.2.3.4",
            ["ImagePath"] = @"C:\Temp\suspect.exe"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        var finding = Assert.Single(findings);
        Assert.Equal("D09-REP-BAD-IP", finding.RuleId);
        Assert.Equal(Severity.High, finding.Severity);
        Assert.Equal(0.9, finding.Confidence);
    }

    [Fact]
    public async Task ConnectionOpened_LocalBadIp_WithoutImagePath_ReturnsBadIpWithoutHttpRequest()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(0, 0, 35, 0));
        var detector = CreateDetector(handler);
        var ev = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "203.0.113.50"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        var finding = Assert.Single(findings);
        Assert.Equal(ev.Id, finding.EventId);
        Assert.Equal("D09-REP-BAD-IP", finding.RuleId);
        Assert.Equal(Severity.High, finding.Severity);
        Assert.Equal(0.9, finding.Confidence);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_PublicUnknownIp_WithoutImagePath_ReturnsEmptyAndSendsNoHttpRequest()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(5, 0, 20, 40));
        var detector = CreateDetector(handler, badIpsContent: "203.0.113.50\n");
        var ev = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "198.51.100.7"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        Assert.Empty(findings);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_PublicUnknownIp_UnderProgramFiles_SendsNoHttpRequest()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(5, 0, 20, 40));
        var detector = CreateDetector(handler, badIpsContent: "203.0.113.50\n");
        var ev = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "198.51.100.7",
            ["ImagePath"] = @"C:\Program Files\Contoso\app.exe"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        Assert.Empty(findings);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectionOpened_PublicUnknownIp_InUserDirectory_AllowsOnlineRequest()
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(4, 0, 20, 40));
        var detector = CreateDetector(handler, badIpsContent: "203.0.113.50\n");
        var ev = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "198.51.100.7",
            ["ImagePath"] = @"C:\Users\test\AppData\Local\app.exe"
        });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        var req = Assert.Single(handler.Requests);
        Assert.Equal("https://www.virustotal.com/api/v3/ip_addresses/198.51.100.7", req.RequestUri!.ToString());
        var finding = Assert.Single(findings);
        Assert.Equal(ev.Id, finding.EventId);
        Assert.Equal("D09-REP-BAD-IP", finding.RuleId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ConnectionOpened_EmptyOrWhitespaceImagePath_IsTreatedAsAbsent(string imagePath)
    {
        var handler = FakeHttpHandler.WithJson(BuildStatsJson(5, 0, 20, 40));
        var detector = CreateDetector(handler, badIpsContent: "203.0.113.50\n");

        var unknownIpEvent = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "198.51.100.7",
            ["ImagePath"] = imagePath
        });
        Assert.Empty(await detector.AnalyzeAsync(unknownIpEvent, CancellationToken.None));

        var localBadIpEvent = MakeEvent("ConnectionOpened", path: null, data: new Dictionary<string, string>
        {
            ["RemoteAddress"] = "203.0.113.50",
            ["ImagePath"] = imagePath
        });
        var badFindings = await detector.AnalyzeAsync(localBadIpEvent, CancellationToken.None);
        Assert.Equal("D09-REP-BAD-IP", Assert.Single(badFindings).RuleId);

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task DetectorLogsAndHandlerExceptions_NeverContainApiKey()
    {
        var detLogger = new CapturingLogger<ThreatIntelDetector>();
        var vtLogger = new CapturingLogger<VirusTotalClient>();
        var handler = new FakeHttpHandler((_, _) => throw new HttpRequestException($"Erreur avec {TestApiKey}"));
        var detector = CreateDetector(handler, detectorLogger: detLogger, vtLogger: vtLogger);
        var filePath = WriteSampleFile("leak-check", out _);
        var ev = MakeEvent("ProcessStarted", path: filePath, data: new Dictionary<string, string> { ["IsSystem"] = "false" });

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        Assert.Empty(findings);
        foreach (var entry in detLogger.Entries.Concat(vtLogger.Entries))
        {
            Assert.DoesNotContain(TestApiKey, entry.Message, StringComparison.Ordinal);
            if (entry.Exception is not null)
                Assert.DoesNotContain(TestApiKey, entry.Exception.ToString(), StringComparison.Ordinal);
        }
    }

    public void Dispose()
    {
        _tempDb.Dispose();
        try { Directory.Delete(_tempRoot, recursive: true); }
        catch (IOException) { }
    }
}
