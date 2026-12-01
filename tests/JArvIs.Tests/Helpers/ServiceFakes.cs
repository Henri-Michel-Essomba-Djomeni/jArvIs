using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Ipc;

namespace JArvIs.Tests.Helpers;

internal sealed class FakeModuleSwitch : IModuleSwitch
{
    private readonly HashSet<string> _disabled;

    public FakeModuleSwitch(params string[] disabled) => _disabled = new HashSet<string>(disabled);

    public bool IsEnabled(string moduleCode) => !_disabled.Contains(moduleCode);
}

internal sealed class FakeSensor : ISensor
{
    public Guid PublishedId { get; private set; }

    public string Name => "FakeSensor";
    public string ModuleCode => "D02";

    public async Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        var securityEvent = TestEvents.New();
        PublishedId = securityEvent.Id;
        await publisher.PublishAsync(securityEvent, ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeDetector : IDetector
{
    private int _calls;

    public FakeDetector(string moduleCode = "D01") => ModuleCode = moduleCode;

    public string Name => "FakeDetector";
    public string ModuleCode { get; }
    public int AnalyzeCalls => Volatile.Read(ref _calls);

    public bool Handles(SecurityEvent securityEvent) => true;

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        IReadOnlyList<Finding> findings = new[]
        {
            new Finding(Guid.NewGuid(), securityEvent.Id, "D01-FAKE", Severity.Low, 0.5, "faux finding")
        };
        return Task.FromResult(findings);
    }
}

internal sealed class ThrowingDetector : IDetector
{
    public string Name => "ThrowingDetector";
    public string ModuleCode => "D01";

    public bool Handles(SecurityEvent securityEvent) => true;

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct) =>
        throw new InvalidOperationException("détecteur défaillant (test)");
}

internal sealed class FakeIpcHandler : IIpcHandler
{
    private readonly string _type;
    private readonly bool _requiresAdmin;
    private readonly bool _throws;

    public FakeIpcHandler(string type, bool requiresAdmin = false, bool throws = false)
    {
        _type = type;
        _requiresAdmin = requiresAdmin;
        _throws = throws;
    }

    public IReadOnlyCollection<string> MessageTypes => new[] { _type };

    public bool RequiresAdmin(string messageType) => _requiresAdmin;

    public Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct) =>
        _throws ? throw new InvalidOperationException("boom") : Task.FromResult<object?>(new { ok = true });
}

internal sealed class FakeJournal : IJournal
{
    public List<JournalEntry> Entries { get; } = new();

    public Task AppendAsync(JournalEntry entry, CancellationToken ct)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<JournalEntry>>(Entries);
}

internal sealed class ErrorIpcHandler : IIpcHandler
{
    private readonly string _code;

    public ErrorIpcHandler(string code) => _code = code;

    public IReadOnlyCollection<string> MessageTypes => new[] { "Fail" };

    public bool RequiresAdmin(string messageType) => false;

    public Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct) =>
        throw new IpcException(_code);
}

internal sealed class FakeResponder : IResponder
{
    private readonly ActionResult _result;

    public FakeResponder(bool success = true) =>
        _result = new ActionResult(Guid.NewGuid(), success, success ? "ok" : "échec", false);

    public List<ResponseRequest> Requests { get; } = new();

    public Task<ActionResult> ExecuteAsync(ResponseRequest request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(_result);
    }

    public Task<ActionResult> UndoAsync(Guid actionId, CancellationToken ct) => Task.FromResult(_result);
}