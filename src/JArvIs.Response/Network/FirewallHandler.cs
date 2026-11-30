using System.Net;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Response.Network;

public sealed class FirewallHandler : IActionHandler
{
    private static readonly ActionKind[] Handled = { ActionKind.BlockConnection };

    private readonly FirewallController _firewall;

    public FirewallHandler(FirewallController firewall) => _firewall = firewall;

    public IReadOnlyCollection<ActionKind> Kinds => Handled;

    public async Task<HandlerResult> ExecuteAsync(Guid actionId, ResponseRequest request, CancellationToken ct)
    {
        if (!IPAddress.TryParse(request.Target, out var address))
            return HandlerResult.Failed("adresse IP invalide");

        var result = await _firewall.BlockAsync(actionId, address, ct);
        return result.Success
            ? HandlerResult.Done($"Connexions sortantes vers {address} bloquées",
                StorageJson.Serialize(new { rule = FirewallController.RuleName(actionId), remoteIp = address.ToString() }))
            : HandlerResult.Failed(result.Message);
    }

    public async Task<HandlerResult> UndoAsync(ActionRecord action, CancellationToken ct)
    {
        if (action.Kind != ActionKind.BlockConnection)
            return HandlerResult.Failed("cette action n'est pas réversible");

        var result = await _firewall.UnblockAsync(action.Id, ct);
        return result.Success ? HandlerResult.Done($"Blocage levé ({result.Message})", null) : HandlerResult.Failed(result.Message);
    }
}