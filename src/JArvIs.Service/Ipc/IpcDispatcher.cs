using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;

namespace JArvIs.Service.Ipc;

/// <summary>Aiguille un message JSON vers le bon IIpcHandler (9.4). Indépendant du tube, donc testable.</summary>
public sealed class IpcDispatcher
{
    private readonly Dictionary<string, IIpcHandler> _handlers = new(StringComparer.Ordinal);
    private readonly IJournal _journal;
    private readonly ILogger<IpcDispatcher> _logger;

    public IpcDispatcher(IEnumerable<IIpcHandler> handlers, IJournal journal, ILogger<IpcDispatcher> logger)
    {
        _journal = journal;
        _logger = logger;

        foreach (var handler in handlers)
            foreach (var type in handler.MessageTypes)
                if (!_handlers.TryAdd(type, handler))
                    logger.LogWarning("Type IPC {Type} déjà pris, gestionnaire ignoré : {Handler}", type, handler.GetType().Name);
    }

    public async Task<IpcResponse> DispatchAsync(string line, Func<bool> isAdmin, CancellationToken ct)
    {
        IpcRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<IpcRequest>(line, IpcJson.Options);
        }
        catch (JsonException)
        {
            return IpcResponse.Failure(null, "bad_request");
        }

        if (request is null || string.IsNullOrEmpty(request.Type))
            return IpcResponse.Failure(request?.Id, "bad_request");

        try
        {
            if (!_handlers.TryGetValue(request.Type, out var handler))
                return IpcResponse.Failure(request.Id, "unknown_type");

            if (handler.RequiresAdmin(request.Type) && !isAdmin())
                return IpcResponse.Failure(request.Id, "admin_required");

            var payload = await handler.HandleAsync(request.Type, request.Payload, ct);
            return new IpcResponse(request.Id, request.Type, payload, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (IpcException ex)
        {
            return IpcResponse.Failure(request.Id, ex.Code);
        }
        catch (Exception ex)
        {
            await LogFailureAsync(request.Type, ex, ct);
            return IpcResponse.Failure(request.Id, "internal");
        }
    }

    private async Task LogFailureAsync(string type, Exception ex, CancellationToken ct)
    {
        _logger.LogError(ex, "Erreur dans le gestionnaire du message {Type}", type);
        try
        {
            await _journal.AppendAsync(new JournalEntry(Guid.NewGuid(), DateTimeOffset.UtcNow, "Error", "Ipc",
                $"Erreur interne dans le gestionnaire du message {type}", null, null), ct);
        }
        catch (Exception journalError)
        {
            _logger.LogError(journalError, "Impossible de journaliser l'erreur IPC");
        }
    }
}