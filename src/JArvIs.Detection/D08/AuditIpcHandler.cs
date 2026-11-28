using System.Text.Json;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D08;

/// <summary>Gestionnaire IPC pour le message « RunAudit » (audit à la demande, non administrateur).</summary>
public sealed class AuditIpcHandler : IIpcHandler, IDisposable
{
    public const string MessageTypeName = "RunAudit";

    private static readonly string[] Types = [MessageTypeName];

    private readonly AuditEngine _engine;
    private readonly ILogger<AuditIpcHandler> _logger;
    private readonly SemaphoreSlim _semaphore = new(1);
    private Task<AuditReport>? _activeAudit;

    public AuditIpcHandler(AuditEngine engine, ILogger<AuditIpcHandler> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        try
        {
            if (!string.Equals(messageType, MessageTypeName, StringComparison.Ordinal))
            {
                _logger.LogWarning("Message IPC non pris en charge par AuditIpcHandler : {Type}.", messageType);
                return new { error = "Type de message IPC non pris en charge." };
            }

            Task<AuditReport> auditTask;
            await _semaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_activeAudit is { IsCompleted: false } existing)
                {
                    auditTask = existing;
                }
                else
                {
                    _activeAudit = _engine.RunAsync(ct);
                    auditTask = _activeAudit;
                }
            }
            finally
            {
                _semaphore.Release();
            }

            return await auditTask.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors du traitement IPC du message {Type}.", messageType);
            return new { error = "Erreur interne lors de l'exécution de l'audit." };
        }
    }

    public void Dispose() => _semaphore.Dispose();
}
