using System.Security.Cryptography;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Response;
using JArvIs.Response.Quarantine;

namespace JArvIs.Tests.Helpers;

internal sealed class FakeQuarantineKeyStore : IQuarantineKeyStore
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    public byte[] GetOrCreateKey() => _key.ToArray();
}

internal sealed class FakeActionHandler : IActionHandler
{
    private readonly ActionKind _kind;
    private readonly bool _succeeds;
    private readonly string? _undoDataJson;

    public FakeActionHandler(ActionKind kind, bool succeeds = true, string? undoDataJson = "{\"u\":1}")
    {
        _kind = kind;
        _succeeds = succeeds;
        _undoDataJson = undoDataJson;
    }

    public List<ResponseRequest> Executed { get; } = new();
    public List<ActionRecord> Undone { get; } = new();

    public IReadOnlyCollection<ActionKind> Kinds => new[] { _kind };

    public Task<HandlerResult> ExecuteAsync(Guid actionId, ResponseRequest request, CancellationToken ct)
    {
        Executed.Add(request);
        return Task.FromResult(_succeeds ? HandlerResult.Done("ok", _undoDataJson) : HandlerResult.Failed("échec simulé"));
    }

    public Task<HandlerResult> UndoAsync(ActionRecord action, CancellationToken ct)
    {
        Undone.Add(action);
        return Task.FromResult(HandlerResult.Done("annulé", null));
    }
}