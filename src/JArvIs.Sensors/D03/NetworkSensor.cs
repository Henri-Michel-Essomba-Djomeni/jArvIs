using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D03;

/// <summary>Lit la table TCP toutes les 3 secondes et publie ConnectionOpened et PortListening (chapitre 17.3).</summary>
public sealed class NetworkSensor : ISensor
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    private readonly ILogger<NetworkSensor> _logger;
    private readonly BaselineStore _baseline;
    private IEventPublisher? _publisher;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public NetworkSensor(ILogger<NetworkSensor> logger, BaselineStore baseline)
    {
        _logger = logger;
        _baseline = baseline;
    }

    public string Name => "D03.NetworkSensor";
    public string ModuleCode => "D03";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loop = Task.Run(() => PollAsync(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task PollAsync(CancellationToken ct)
    {
        HashSet<TcpConnection>? previous = null;   // le premier tour sert de référence
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    var current = TcpTable.Read();
                    if (previous is null) EnsureBaseline(current);

                    var changes = NetworkDiff.Compute(previous, current);
                    foreach (var c in changes.NewListeners) Publish("PortListening", c);
                    foreach (var c in changes.NewConnections) Publish("ConnectionOpened", c);

                    previous = new HashSet<TcpConnection>(current);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "D03 : erreur de lecture de la table TCP.");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { /* arrêt du service */ }
    }

    /// <summary>Premier démarrage : la liste des ports en écoute devient la baseline.</summary>
    private void EnsureBaseline(IReadOnlyList<TcpConnection> first)
    {
        try
        {
            if (_baseline.Exists) return;
            _baseline.Save(first.Where(c => c.State == TcpTable.Listen).Select(c => c.LocalPort));
            _logger.LogInformation("D03 : baseline des ports en écoute créée.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D03 : impossible d'écrire la baseline des ports.");
        }
    }

    private void Publish(string kind, TcpConnection c)
    {
        try
        {
            string? image = ImagePaths.TryGetProcessImage(c.ProcessId);
            var data = new Dictionary<string, string>
            {
                ["ProcessId"] = c.ProcessId.ToString(),
                ["LocalAddress"] = c.LocalAddress.ToString(),
                ["LocalPort"] = c.LocalPort.ToString(),
            };
            if (kind == "ConnectionOpened")
            {
                data["RemoteAddress"] = c.RemoteAddress.ToString();
                data["RemotePort"] = c.RemotePort.ToString();
            }
            if (image is not null) data["ImagePath"] = image;

            var ev = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D03.Network",
                kind, c.ProcessId, image, null, data);
            _ = _publisher!.PublishAsync(ev).AsTask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D03 : erreur à la publication de {Kind}.", kind);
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
