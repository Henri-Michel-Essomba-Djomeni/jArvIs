using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D08;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Detection.D08;

public sealed class AuditIpcHandlerTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly JArvIsPaths _paths;

    public AuditIpcHandlerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jarvis_audit_ipc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        _paths = new JArvIsPaths(_tempRoot);
    }

    [Fact]
    public void Metadata_DeclaresRunAudit_AndDoesNotRequireAdmin()
    {
        using var handler = CreateHandler([]);

        Assert.Contains("RunAudit", handler.MessageTypes);
        Assert.False(handler.RequiresAdmin("RunAudit"));
    }

    [Fact]
    public async Task HandleAsync_ReturnsCompleteReport_IncludingPassedChecks()
    {
        var checks = new IAuditCheck[]
        {
            new StaticCheck("D08-PASS", AuditStatus.Pass, Severity.Info),
            new StaticCheck("D08-FAIL", AuditStatus.Fail, Severity.High)
        };

        using var handler = CreateHandler(checks);
        var payload = JsonDocument.Parse("{}").RootElement;

        var result = await handler.HandleAsync("RunAudit", payload, CancellationToken.None);

        var report = Assert.IsType<AuditReport>(result);
        Assert.Equal(2, report.Items.Count);
        Assert.Contains(report.Items, i => i.Id == "D08-PASS" && i.Status == AuditStatus.Pass);
        Assert.Contains(report.Items, i => i.Id == "D08-FAIL" && i.Status == AuditStatus.Fail);
    }

    [Fact]
    public async Task HandleAsync_ConcurrentCalls_RunOnlyOneAuditAndShareResult()
    {
        var gateCheck = new GatedCheck("D08-GATED");
        using var handler = CreateHandler([gateCheck]);
        var payload = JsonDocument.Parse("{}").RootElement;

        var call1 = handler.HandleAsync("RunAudit", payload, CancellationToken.None);
        await gateCheck.Entered.Task;

        var call2 = handler.HandleAsync("RunAudit", payload, CancellationToken.None);
        await Task.Delay(50);
        Assert.Equal(1, gateCheck.CallCount);

        gateCheck.Release.TrySetResult();
        var results = await Task.WhenAll(call1, call2);

        Assert.Equal(1, gateCheck.CallCount);
        var report1 = Assert.IsType<AuditReport>(results[0]);
        var report2 = Assert.IsType<AuditReport>(results[1]);
        Assert.Same(report1, report2);
    }

    [Fact]
    public async Task HandleAsync_UnsupportedMessage_ReturnsCleanErrorWithoutException()
    {
        using var handler = CreateHandler([]);
        var payload = JsonDocument.Parse("{}").RootElement;

        var result = await handler.HandleAsync("UnknownType", payload, CancellationToken.None);

        Assert.NotNull(result);
        Assert.IsNotType<AuditReport>(result);
    }

    private AuditIpcHandler CreateHandler(IAuditCheck[] checks)
    {
        var engine = new AuditEngine(checks, _paths, NullLogger<AuditEngine>.Instance);
        return new AuditIpcHandler(engine, NullLogger<AuditIpcHandler>.Instance);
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

    private sealed class GatedCheck(string id) : IAuditCheck
    {
        private int _callCount;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CallCount => Volatile.Read(ref _callCount);
        public string Id => id;

        public async Task<AuditItem> RunAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _callCount);
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
            return new AuditItem(id, id, AuditStatus.Pass, Severity.Info, "ok", "aucune");
        }
    }
}
