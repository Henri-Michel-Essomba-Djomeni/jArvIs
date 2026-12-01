using System.Text.Json;
using JArvIs.Core.Config;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Decision.Config;

namespace JArvIs.Service.Ipc;

/// <summary>GetModules (tous), SetModule et SetAutonomy (administrateur). Chaque changement est journalisé.</summary>
public sealed class ConfigIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "GetModules", "SetModule", "SetAutonomy" };

    private readonly ModuleSwitch _modules;
    private readonly AutonomyConfigProvider _autonomy;
    private readonly IJournal _journal;
    private readonly TimeProvider _time;
    private readonly ILogger<ConfigIpcHandler> _logger;

    public ConfigIpcHandler(ModuleSwitch modules, AutonomyConfigProvider autonomy, IJournal journal,
        TimeProvider time, ILogger<ConfigIpcHandler> logger)
    {
        _modules = modules;
        _autonomy = autonomy;
        _journal = journal;
        _time = time;
        _logger = logger;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => messageType != "GetModules";

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        switch (messageType)
        {
            case "GetModules":
                return _modules.GetAll().Select(m => new ModuleInfo(m.Code, m.Enabled)).ToList();

            case "SetModule":
                var module = IpcPayload.Require<SetModuleRequest>(payload);
                try
                {
                    _modules.SetEnabled(module.Code, module.Enabled);
                }
                catch (ArgumentException)
                {
                    throw new IpcException("bad_request", $"Module inconnu : {module.Code}");
                }
                await JournalAsync($"Module {module.Code} {(module.Enabled ? "activé" : "désactivé")} par l'utilisateur", ct);
                return new OkResponse(true);

            case "SetAutonomy":
                var autonomy = IpcPayload.Require<SetAutonomyRequest>(payload);
                try
                {
                    _autonomy.Save(new AutonomyConfig(autonomy.ObserveBelow, autonomy.AutoActFrom, autonomy.AllowAutoActions));
                }
                catch (ArgumentException)
                {
                    throw new IpcException("bad_request", "Valeurs d'autonomie invalides");
                }
                await JournalAsync($"Autonomie modifiée : observation sous {autonomy.ObserveBelow}, action automatique dès {autonomy.AutoActFrom}, " +
                                   $"actions automatiques {(autonomy.AllowAutoActions ? "autorisées" : "interdites")}", ct);
                return new OkResponse(true);

            default:
                throw new NotSupportedException($"Message non géré : {messageType}");
        }
    }

    // Le changement est déjà appliqué : une panne du journal ne doit pas le faire passer pour un échec.
    private async Task JournalAsync(string message, CancellationToken ct)
    {
        try
        {
            await _journal.AppendAsync(new JournalEntry(Guid.NewGuid(), _time.GetUtcNow(), "Info", "Config", message, null, null), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Impossible de journaliser le changement de configuration");
        }
    }
}