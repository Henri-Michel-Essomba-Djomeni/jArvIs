using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D02.Registry;

/// <summary>Interroge le registre toutes les 5 secondes (plus simple et plus sûr que les notifications).</summary>
public sealed class RegistrySensor : ISensor
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private const int MaxIncompleteStarts = 3;

    private readonly ILogger<RegistrySensor> _logger;
    private IEventPublisher? _publisher;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _incompleteStarts;

    public RegistrySensor(ILogger<RegistrySensor> logger) => _logger = logger;

    public string Name => "D02.RegistrySensor";
    public string ModuleCode => "D02";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loop = Task.Run(() => PollAsync(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task PollAsync(CancellationToken ct)
    {
        RegistrySnapshot? previous = null;   // le premier tour (complet) sert de référence
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    var current = RegistryReader.ReadAll();
                    if (previous is not null)
                    {
                        var changes = RegistryDiff.Compute(previous.Values, current.Values);
                        foreach (var change in RegistryDiff.IgnoreNewProfiles(changes, previous.LoadedSids, current.LoadedSids))
                            Publish(change);
                    }
                    previous = Next(previous, current);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "D02 : erreur de lecture du registre.");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { /* arrêt du service */ }
    }

    /// <summary>Choisit la référence du prochain tour (relevé incomplet : on ne perd pas les valeurs déjà connues).</summary>
    private RegistrySnapshot? Next(RegistrySnapshot? previous, RegistrySnapshot current)
    {
        if (current.Complete) return current;

        if (previous is null)
        {
            // Pas encore de référence : on réessaie, mais on finit par accepter un relevé incomplet
            // (une clé durablement illisible ne doit pas rendre le capteur aveugle).
            return ++_incompleteStarts >= MaxIncompleteStarts ? current : null;
        }

        var sids = new HashSet<string>(previous.LoadedSids, StringComparer.OrdinalIgnoreCase);
        sids.UnionWith(current.LoadedSids);
        return new RegistrySnapshot(RegistryDiff.Merge(previous.Values, current.Values), sids, false);
    }

    private void Publish(RegistryValueChange change)
    {
        try
        {
            var data = new Dictionary<string, string>
            {
                ["Key"] = change.Key,
                ["ValueName"] = change.ValueName,
                ["NewValue"] = change.NewValue,
            };
            if (change.OldValue is not null) data["OldValue"] = change.OldValue;

            string? exe = RegistryPathExtractor.Extract(change.NewValue);
            if (exe is not null) data["Path"] = exe;

            var ev = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.Registry",
                "RegistryValueSet", null, exe, null, data);
            _ = _publisher!.PublishAsync(ev).AsTask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D02 : erreur à la publication d'un RegistryValueSet.");
        }
    }

    public async Task StopAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        if (_loop is not null)
        {
            try { await _loop.WaitAsync(TimeSpan.FromSeconds(2), ct); }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
        }
        _cts?.Dispose();
    }
}
