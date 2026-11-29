using System.Text.Json;
using System.Text.Json.Serialization;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D08;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D08;

public sealed class AuditEngineTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;

    public AuditEngineTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_audit_engine_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _paths = new JArvIsPaths(_tempRoot);
    }

    [Fact]
    public async Task RunAsync_ExceptionInCheck_GivesUnknownWithoutTrace_OthersContinue()
    {
        var checks = new IAuditCheck[]
        {
            new ThrowingCheck("D08-FAILING"),
            new StaticCheck("D08-OK", AuditStatus.Pass, Severity.Info)
        };

        var engine = new AuditEngine(checks, _paths, NullLogger<AuditEngine>.Instance);
        var report = await engine.RunAsync(CancellationToken.None);

        Assert.Equal(2, report.Items.Count);
        Assert.Equal(AuditStatus.Unknown, report.Items[0].Status);
        Assert.Contains("panne simulée", report.Items[0].Detail);
        Assert.DoesNotContain("at ", report.Items[0].Detail, StringComparison.Ordinal);
        Assert.Equal(AuditStatus.Pass, report.Items[1].Status);
    }

    [Fact]
    public async Task RunAsync_TimeoutExpired_MarksBlockingAndRemainingChecksUnknown()
    {
        var checks = new IAuditCheck[]
        {
            new BlockingCheck("D08-SLOW"),
            new StaticCheck("D08-AFTER", AuditStatus.Pass, Severity.Info)
        };

        var engine = new AuditEngine(
            checks,
            _paths,
            NullLogger<AuditEngine>.Instance,
            timeout: TimeSpan.FromMilliseconds(80));

        var report = await engine.RunAsync(CancellationToken.None);

        Assert.Equal(2, report.Items.Count);
        Assert.All(report.Items, item => Assert.Equal(AuditStatus.Unknown, item.Status));
    }

    [Fact]
    public async Task RunAsync_UpdatesLastReport_AndGeneratedAtIsUtc()
    {
        var fixedNow = new DateTimeOffset(2026, 11, 28, 14, 30, 15, TimeSpan.FromHours(2));
        var engine = new AuditEngine(
            [new StaticCheck("D08-OK", AuditStatus.Pass, Severity.Info)],
            _paths,
            NullLogger<AuditEngine>.Instance,
            TimeSpan.FromSeconds(60),
            new FixedTimeProvider(fixedNow));

        Assert.Null(engine.LastReport);

        var report = await engine.RunAsync(CancellationToken.None);

        Assert.Same(report, engine.LastReport);
        Assert.Equal(TimeSpan.Zero, report.GeneratedAt.Offset);
        Assert.Equal(fixedNow.UtcDateTime, report.GeneratedAt.UtcDateTime);
    }

    [Fact]
    public async Task RunAsync_WritesReadableCamelCaseJsonReportInLogsDir()
    {
        var fixedNow = new DateTimeOffset(2026, 11, 28, 15, 45, 30, TimeSpan.Zero);
        var engine = new AuditEngine(
            [new StaticCheck("D08-TEST", AuditStatus.Warn, Severity.Medium)],
            _paths,
            NullLogger<AuditEngine>.Instance,
            TimeSpan.FromSeconds(60),
            new FixedTimeProvider(fixedNow));

        await engine.RunAsync(CancellationToken.None);

        var expectedFile = Path.Combine(_paths.Logs, "audit-20261128-154530.json");
        Assert.True(File.Exists(expectedFile));

        var rawJson = await File.ReadAllTextAsync(expectedFile);
        Assert.Contains("\"generatedAt\"", rawJson);
        Assert.Contains("\"Warn\"", rawJson);
        Assert.Contains("\"Medium\"", rawJson);

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };
        var reloaded = JsonSerializer.Deserialize<AuditReport>(rawJson, options);
        Assert.NotNull(reloaded);
        var item = Assert.Single(reloaded!.Items);
        Assert.Equal("D08-TEST", item.Id);
        Assert.Equal(AuditStatus.Warn, item.Status);
        Assert.Equal(Severity.Medium, item.Severity);
    }

    [Fact]
    public async Task RunAsync_WriteError_IsLoggedAndStillReturnsReport()
    {
        // Créer un fichier ordinaire à l'emplacement du dossier logs pour provoquer une IOException lors de l'écriture
        File.WriteAllText(_paths.Logs, "blocage volontaire");

        var logger = new RecordingLogger<AuditEngine>();
        var engine = new AuditEngine(
            [new StaticCheck("D08-OK", AuditStatus.Pass, Severity.Info)],
            _paths,
            logger);

        var report = await engine.RunAsync(CancellationToken.None);

        Assert.Single(report.Items);
        Assert.Equal(AuditStatus.Pass, report.Items[0].Status);
        Assert.Same(report, engine.LastReport);
        Assert.NotEmpty(logger.Warnings);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class StaticCheck(string id, AuditStatus status, Severity severity) : IAuditCheck
    {
        public string Id => id;
        public Task<AuditItem> RunAsync(CancellationToken ct) =>
            Task.FromResult(new AuditItem(id, id, status, severity, "détail", "recommandation"));
    }

    private sealed class ThrowingCheck(string id) : IAuditCheck
    {
        public string Id => id;
        public Task<AuditItem> RunAsync(CancellationToken ct) =>
            throw new InvalidOperationException("panne simulée");
    }

    private sealed class BlockingCheck(string id) : IAuditCheck
    {
        public string Id => id;
        public async Task<AuditItem> RunAsync(CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new AuditItem(id, id, AuditStatus.Pass, Severity.Info, string.Empty, string.Empty);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<string> Warnings { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
                Warnings.Add(formatter(state, exception));
        }
    }
}
