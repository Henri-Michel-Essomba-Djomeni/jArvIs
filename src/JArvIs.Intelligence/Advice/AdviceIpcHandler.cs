using System.Text.Json;
using JArvIs.Core.Contracts;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>Gestionnaire IPC pour la récupération et le marquage des conseils (non administrateur).</summary>
public sealed class AdviceIpcHandler : IIpcHandler
{
    private static readonly string[] Types =
    [
        AdviceMessages.GetAdvice,
        AdviceMessages.MarkAdvice
    ];

    private readonly AdviceService _adviceService;
    private readonly ILogger<AdviceIpcHandler> _logger;

    public AdviceIpcHandler(AdviceService adviceService, ILogger<AdviceIpcHandler> logger)
    {
        _adviceService = adviceService;
        _logger = logger;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        try
        {
            return messageType switch
            {
                AdviceMessages.GetAdvice => await HandleGetAdviceAsync(payload, ct).ConfigureAwait(false),
                AdviceMessages.MarkAdvice => await HandleMarkAdviceAsync(payload, ct).ConfigureAwait(false),
                _ => new AdviceMessages.CommandResult(false, "unknown_message_type")
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new AdviceMessages.CommandResult(false, "cancelled");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D11 : erreur IPC pour le message {Type}.", messageType);
            return new AdviceMessages.CommandResult(false, "internal");
        }
    }

    private async Task<object?> HandleGetAdviceAsync(JsonElement payload, CancellationToken ct)
    {
        if (!TryParseOnUiLaunch(payload, out var onUiLaunch))
            return new AdviceMessages.CommandResult(false, "invalid_payload");

        return await _adviceService.GetAdviceAsync(onUiLaunch, ct).ConfigureAwait(false);
    }

    private async Task<object?> HandleMarkAdviceAsync(JsonElement payload, CancellationToken ct)
    {
        if (!TryParseMarkRequest(payload, out var id, out var status))
            return new AdviceMessages.CommandResult(false, "invalid_payload");

        var marked = await _adviceService.MarkAsync(id, status, ct).ConfigureAwait(false);
        return marked
            ? new AdviceMessages.CommandResult(true)
            : new AdviceMessages.CommandResult(false, "unknown_advice_id");
    }

    private static bool TryParseOnUiLaunch(JsonElement payload, out bool onUiLaunch)
    {
        onUiLaunch = false;

        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return true;

        if (payload.ValueKind != JsonValueKind.Object)
            return false;

        if (payload.TryGetProperty("onUiLaunch", out var prop))
        {
            if (prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                onUiLaunch = prop.GetBoolean();
                return true;
            }
            return false;
        }

        return true;
    }

    private static bool TryParseMarkRequest(JsonElement payload, out string id, out AdviceStatus status)
    {
        id = string.Empty;
        status = default;

        if (payload.ValueKind != JsonValueKind.Object)
            return false;

        if (!payload.TryGetProperty("id", out var idProp) || idProp.ValueKind != JsonValueKind.String)
            return false;

        var rawId = idProp.GetString();
        if (string.IsNullOrWhiteSpace(rawId) || !string.Equals(rawId, rawId.Trim(), StringComparison.Ordinal))
            return false;

        if (!payload.TryGetProperty("status", out var statusProp) || statusProp.ValueKind != JsonValueKind.String)
            return false;

        var rawStatus = statusProp.GetString();
        if (string.Equals(rawStatus, "read", StringComparison.OrdinalIgnoreCase))
            status = AdviceStatus.Read;
        else if (string.Equals(rawStatus, "ignored", StringComparison.OrdinalIgnoreCase))
            status = AdviceStatus.Ignored;
        else
            return false;

        id = rawId;
        return true;
    }
}
