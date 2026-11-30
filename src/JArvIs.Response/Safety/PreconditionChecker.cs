using System.Net;
using JArvIs.Core.Models;
using JArvIs.Decision.Safety;

namespace JArvIs.Response.Safety;

/// <summary>Vérifications avant toute action (11.3 étape 2) : cible protégée, adresse locale, confirmation, cooldown.</summary>
public sealed class PreconditionChecker
{
    private readonly ProtectedTargets _protected;
    private readonly IProcessResolver _processes;
    private readonly ActionCooldown _cooldown;

    public PreconditionChecker(ProtectedTargets protectedTargets, IProcessResolver processes, ActionCooldown cooldown)
    {
        _protected = protectedTargets;
        _processes = processes;
        _cooldown = cooldown;
    }

    public PreconditionResult Check(ResponseRequest request)
    {
        switch (request.Kind)
        {
            case ActionKind.QuarantineFile:
                if (_protected.IsProtectedFile(request.Target))
                    return PreconditionResult.Denied("cible protégée : ce fichier ne peut pas être modifié par jArvIs");
                break;

            case ActionKind.SuspendProcess or ActionKind.TerminateProcess:
                if (!ProcessTarget.TryParse(request.Target, out var pid, out _))
                    return PreconditionResult.Denied("cible de processus invalide");
                var identity = _processes.Resolve(pid);
                if (_protected.IsProtectedProcess(pid, identity?.Name, identity?.ImagePath))
                    return PreconditionResult.Denied("cible protégée : processus système ou jArvIs");
                break;

            case ActionKind.BlockConnection:
                if (!IPAddress.TryParse(request.Target, out var address))
                    return PreconditionResult.Denied("adresse IP invalide");
                if (!NetworkAddress.IsPublic(address))
                    return PreconditionResult.Denied("adresse locale refusée : jArvIs ne coupe pas son propre réseau");
                break;

            case ActionKind.Restore:
                return PreconditionResult.Ok;   // restaurer rend un fichier à l'utilisateur : jamais bloqué

            default:
                return PreconditionResult.Denied($"{request.Kind} n'est pas une action exécutable");
        }

        if (request.Kind == ActionKind.TerminateProcess && !request.ConfirmedByUser)
            return PreconditionResult.Denied("confirmation de l'utilisateur requise");

        if (_cooldown.IsActive(request.Kind, request.Target))
            return PreconditionResult.Denied("action déjà exécutée récemment sur cette cible");

        return PreconditionResult.Ok;
    }
}