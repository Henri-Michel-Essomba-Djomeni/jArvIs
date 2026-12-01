using System.Globalization;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Correlation;

/// <summary>
/// Détecteur « technique » (module INTEL) : il alimente l'arbre des processus avec
/// ProcessStarted et ProcessExited, et ne produit jamais de finding (13.2).
/// </summary>
public sealed class ProcessTreeFeeder : IDetector
{
    private readonly ProcessTree _tree;
    private readonly ILogger<ProcessTreeFeeder> _logger;

    public ProcessTreeFeeder(ProcessTree tree, ILogger<ProcessTreeFeeder> logger)
    {
        _tree = tree;
        _logger = logger;
    }

    public string Name => "ProcessTreeFeeder";

    public string ModuleCode => "INTEL";

    public bool Handles(SecurityEvent securityEvent) =>
        securityEvent.Kind is "ProcessStarted" or "ProcessExited";

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        // Un détecteur ne doit jamais faire tomber le service (8.1).
        try
        {
            Feed(securityEvent);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ProcessTreeFeeder en erreur sur l'événement {EventId}", securityEvent.Id);
        }

        return Task.FromResult<IReadOnlyList<Finding>>(Array.Empty<Finding>());
    }

    private void Feed(SecurityEvent e)
    {
        if (e.ProcessId is not int pid) return;

        if (e.Kind == "ProcessExited")
        {
            _tree.OnProcessExited(pid);
            return;
        }

        var parentPid = -1; // parent inconnu : aucun processus n'a ce numéro
        if (e.Data.TryGetValue("ParentProcessId", out var rawParent)
            && int.TryParse(rawParent, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedParent))
            parentPid = parsedParent;

        var start = e.Timestamp;
        if (e.Data.TryGetValue("StartTimeUtc", out var rawStart)
            && DateTimeOffset.TryParse(rawStart, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedStart))
            start = parsedStart;

        _tree.OnProcessStarted(pid, parentPid, start, e.Path);
    }
}
