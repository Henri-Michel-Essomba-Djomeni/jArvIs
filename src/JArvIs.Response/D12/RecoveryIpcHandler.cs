using System.Text.Json;
using JArvIs.Core.Contracts;

namespace JArvIs.Response.D12;

/// <summary>RecoveryEnroll { action, pin } et RecoveryVerify { account, pin, factor, value, newPassword? }. Administrateur seulement.</summary>
public sealed class RecoveryIpcHandler : IIpcHandler
{
    private static readonly object BadRequest = new { error = "bad_request" };

    private readonly RecoveryService _service;

    public RecoveryIpcHandler(RecoveryService service) => _service = service;

    public IReadOnlyCollection<string> MessageTypes { get; } = new[] { "RecoveryEnroll", "RecoveryVerify" };

    // Les deux messages sont réservés aux administrateurs (9.4).
    public bool RequiresAdmin(string messageType) => true;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        if (payload.ValueKind != JsonValueKind.Object) return BadRequest;

        if (messageType == "RecoveryVerify")
        {
            return await _service.VerifyAsync(new RecoveryVerifyRequest(
                Text(payload, "account"), Text(payload, "pin"), Text(payload, "factor"),
                Text(payload, "value"), Text(payload, "newPassword")), ct);
        }

        if (messageType == "RecoveryEnroll")
        {
            var pin = Text(payload, "pin");
            switch (Text(payload, "action")?.ToLowerInvariant())
            {
                case "status": return await _service.GetStatusAsync(ct);
                case "enroll": return await _service.EnrollAsync(pin, ct);
                case "regeneratecodes": return await _service.RegenerateCodesAsync(pin, ct);
            }
        }

        return BadRequest;
    }

    private static string? Text(JsonElement payload, string name) =>
        payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}