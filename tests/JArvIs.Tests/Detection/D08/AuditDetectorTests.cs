using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D08;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D08;

public sealed class AuditDetectorTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;

    public AuditDetectorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_audit_det_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _paths = new JArvIsPaths(_tempRoot);
    }

    [Theory]
    [InlineData("AuditRequested", true)]
    [InlineData("ProcessStarted", false)]
    [InlineData("ScanRequested", false)]
    [InlineData("FileModified", false)]
    public void Handles_OnlyReturnsTrueForAuditRequested(string kind, bool expected)
    {
        var detector = CreateDetector([]);
        Assert.Equal("D08", detector.ModuleCode);
        Assert.Equal(expected, detector.Handles(CreateEvent(kind)));
    }

    [Fact]
    public async Task AnalyzeAsync_EmitsOneFindingPerFailAndWarn_NoneForPassOrUnknown()
    {
        var checks = new IAuditCheck[]
        {
            new StaticCheck("D08-PASS", AuditStatus.Pass, Severity.Info),
            new StaticCheck("D08-UNKNOWN", AuditStatus.Unknown, Severity.Info),
            new StaticCheck("D08-WARN", AuditStatus.Warn, Severity.Medium),
            new StaticCheck("D08-FAIL", AuditStatus.Fail, Severity.High)
        };

        var detector = CreateDetector(checks);
        var ev = CreateEvent("AuditRequested");

        var findings = await detector.AnalyzeAsync(ev, CancellationToken.None);

        Assert.Equal(2, findings.Count);
        Assert.DoesNotContain(findings, f => f.RuleId is "D08-PASS" or "D08-UNKNOWN");

        var fail = Assert.Single(findings, f => f.RuleId == "D08-FAIL");
        Assert.Equal(ev.Id, fail.EventId);
        Assert.Equal(Severity.High, fail.Severity);
        Assert.Equal(1.0, fail.Confidence);

        var warn = Assert.Single(findings, f => f.RuleId == "D08-WARN");
        Assert.Equal(ev.Id, warn.EventId);
        Assert.Equal(Severity.Medium, warn.Severity);
        Assert.Equal(0.5, warn.Confidence);
    }

    private AuditDetector CreateDetector(IAuditCheck[] checks)
    {
        var engine = new AuditEngine(checks, _paths, NullLogger<AuditEngine>.Instance);
        return new AuditDetector(engine, NullLogger<AuditDetector>.Instance);
    }

    private static SecurityEvent CreateEvent(string kind) => new(
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        "D08.Audit",
        kind,
        ProcessId: null,
        Path: null,
        Sha256: null,
        Data: new Dictionary<string, string>());

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, true); } catch { /* nettoyage best-effort */ }
    }

    private sealed class StaticCheck(string id, AuditStatus status, Severity severity) : IAuditCheck
    {
        public string Id => id;
        public Task<AuditItem> RunAsync(CancellationToken ct) =>
            Task.FromResult(new AuditItem(id, $"Titre {id}", status, severity, $"Détail {id}", "Recommandation"));
    }
}
