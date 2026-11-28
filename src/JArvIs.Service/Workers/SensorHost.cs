using JArvIs.Core.Contracts;

namespace JArvIs.Service.Workers;

/// <summary>Démarre les capteurs dont le module est activé et les arrête à la fermeture.</summary>
public sealed class SensorHost : IHostedService, IDisposable
{
    private readonly IEnumerable<ISensor> _sensors;
    private readonly IEventPublisher _publisher;
    private readonly IModuleSwitch _modules;
    private readonly ILogger<SensorHost> _logger;
    private readonly List<ISensor> _started = new();
    private readonly CancellationTokenSource _cts = new();

    public SensorHost(IEnumerable<ISensor> sensors, IEventPublisher publisher, IModuleSwitch modules,
        ILogger<SensorHost> logger)
    {
        _sensors = sensors;
        _publisher = publisher;
        _modules = modules;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var sensor in _sensors)
        {
            if (!_modules.IsEnabled(sensor.ModuleCode))
            {
                _logger.LogInformation("Capteur {Sensor} ignoré : module {Module} désactivé", sensor.Name, sensor.ModuleCode);
                continue;
            }

            try
            {
                await sensor.StartAsync(_publisher, _cts.Token);
                _started.Add(sensor);
                _logger.LogInformation("Capteur démarré : {Sensor}", sensor.Name);
            }
            catch (Exception ex)
            {
                // Un capteur ne doit jamais faire tomber le service.
                _logger.LogError(ex, "Échec du démarrage du capteur {Sensor}", sensor.Name);
            }
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _cts.CancelAsync();
        foreach (var sensor in _started)
        {
            try
            {
                await sensor.StopAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Échec de l'arrêt du capteur {Sensor}", sensor.Name);
            }
        }
        _started.Clear();
    }

    public void Dispose() => _cts.Dispose();
}