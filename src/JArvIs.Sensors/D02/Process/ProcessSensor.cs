using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D02.Process;

public sealed class ProcessSensor : ISensor
{
    private readonly ILogger<ProcessSensor> _logger;
    private readonly string _windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private IProcessSource? _source;
    private IEventPublisher? _publisher;

    public ProcessSensor(ILogger<ProcessSensor> logger) => _logger = logger;

    public string Name => "D02.ProcessSensor";
    public string ModuleCode => "D02";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        _source = TryStart(new EtwProcessSource(), "ETW") ?? TryStart(new WmiProcessSource(), "WMI");
        if (_source is null)
            _logger.LogError("D02 : aucune source de processus disponible, capteur inactif.");
        return Task.CompletedTask;
    }

    private IProcessSource? TryStart(IProcessSource source, string label)
    {
        try
        {
            source.ProcessStarted += OnProcessStarted;
            source.Start();
            _logger.LogInformation("D02 : source de processus {Source} active.", label);
            return source;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D02 : source {Source} indisponible, repli.", label);
            source.ProcessStarted -= OnProcessStarted;
            try { source.Stop(); } catch { }
            return null;
        }
    }

    private void OnProcessStarted(ProcessInfo p)
    {
        try
        {
            bool isSystem = p.ImagePath is not null &&
                p.ImagePath.StartsWith(_windir, StringComparison.OrdinalIgnoreCase);

            var cmd = p.CommandLine is { Length: > 500 } c ? c[..500] : p.CommandLine;
            var data = new Dictionary<string, string>
            {
                ["ProcessId"] = p.ProcessId.ToString(),
                ["ParentProcessId"] = p.ParentProcessId.ToString(),
                ["StartTimeUtc"] = p.StartTimeUtc.ToString("O"),
                ["IsSystem"] = isSystem ? "true" : "false",
            };
            if (p.ImagePath is not null) data["Path"] = p.ImagePath;
            if (cmd is not null) data["CommandLine"] = cmd;

            var ev = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow,
                "D02.Process", "ProcessStarted", p.ProcessId, p.ImagePath, null, data);

            // Appel synchrone depuis un thread de la source : on n'attend pas la file.
            _ = _publisher!.PublishAsync(ev).AsTask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D02 : erreur Ã  la publication d'un ProcessStarted.");
        }
    }

    public Task StopAsync(CancellationToken ct)
    {
        _source?.Stop();
        return Task.CompletedTask;
    }
}
