using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Service.Workers;

/// <summary>Lit les événements, les mémorise, les envoie aux détecteurs et publie les findings.</summary>
public sealed class EventDispatcher : BackgroundService
{
    private readonly EventBus _bus;
    private readonly RecentEvents _recent;
    private readonly IEnumerable<IDetector> _detectors;
    private readonly IModuleSwitch _modules;
    private readonly ServiceStatus _status;
    private readonly ILogger<EventDispatcher> _logger;

    public EventDispatcher(EventBus bus, RecentEvents recent, IEnumerable<IDetector> detectors,
        IModuleSwitch modules, ServiceStatus status, ILogger<EventDispatcher> logger)
    {
        _bus = bus;
        _recent = recent;
        _detectors = detectors;
        _modules = modules;
        _status = status;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var securityEvent in _bus.Events.Reader.ReadAllAsync(stoppingToken))
                await ProcessAsync(securityEvent, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }

    private async Task ProcessAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        _recent.Add(securityEvent);
        _status.EventProcessed();

        foreach (var detector in _detectors)
        {
            if (!_modules.IsEnabled(detector.ModuleCode)) continue;

            try
            {
                if (!detector.Handles(securityEvent)) continue;

                var findings = await detector.AnalyzeAsync(securityEvent, ct);
                foreach (var finding in findings)
                    await _bus.Findings.Writer.WriteAsync(finding, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Un détecteur défaillant est ignoré pour cet événement ; les autres continuent.
                _logger.LogError(ex, "Détecteur {Detector} en erreur sur l'événement {EventId}", detector.Name, securityEvent.Id);
            }
        }
    }
}