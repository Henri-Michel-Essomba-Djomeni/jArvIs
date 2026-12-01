using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Correlation;

/// <summary>
/// Regroupe les findings liés en incidents (algorithme définitif du 13.3).
/// L'état des incidents ouverts est gardé en mémoire ; on ne fusionne jamais deux incidents.
/// </summary>
public sealed class Correlator : ICorrelator
{
    private static readonly TimeSpan IncidentWindow = TimeSpan.FromMinutes(10);

    private readonly ProcessTree _tree;
    private readonly ILogger<Correlator> _logger;
    private readonly TimeProvider _clock;
    private readonly object _lock = new();
    private readonly List<IncidentState> _open = new();

    public Correlator(ProcessTree tree, ILogger<Correlator> logger, TimeProvider? clock = null)
    {
        _tree = tree;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public Incident? Correlate(Finding finding, SecurityEvent? triggeringEvent)
    {
        // Étape 1 : événement sorti du cache.
        if (triggeringEvent is null)
        {
            _logger.LogWarning("Finding {RuleId} sans événement déclencheur (sorti du cache) : corrélation impossible.",
                finding.RuleId);
            return null;
        }

        lock (_lock)
        {
            var now = _clock.GetUtcNow();
            _open.RemoveAll(s => now - s.UpdatedAt >= IncidentWindow);

            // Étape 3 : un incident ouvert depuis moins de 10 minutes correspond-il ?
            var match = _open
                .Where(s => Matches(s, triggeringEvent))
                .OrderByDescending(s => s.UpdatedAt)
                .FirstOrDefault();

            // Étape 4 : trouvé, on complète l'incident et on le retourne (toujours, même sans nouveauté).
            if (match is not null)
            {
                Update(match, finding, triggeringEvent, now);
                return match.Incident;
            }

            // Étape 5 : un finding Info ou un audit D08 n'ouvre jamais un incident à lui seul.
            if (finding.Severity == Severity.Info || ModuleOf(finding.RuleId) == "D08")
                return null;

            var incident = new Incident(
                Guid.NewGuid(),
                now,
                new[] { triggeringEvent.Id },
                new[] { finding.Id },
                triggeringEvent.Path,
                triggeringEvent.ProcessId);

            var state = new IncidentState(incident, now);
            Remember(state, triggeringEvent);
            _open.Add(state);
            return incident;
        }
    }

    // Étape 2 : module = préfixe de RuleId avant le premier tiret (D01 dans D01-YARA-EICAR).
    private static string ModuleOf(string ruleId)
    {
        var dash = ruleId.IndexOf('-');
        return dash > 0 ? ruleId[..dash] : ruleId;
    }

    // Une seule condition vraie suffit.
    private bool Matches(IncidentState state, SecurityEvent e)
    {
        var incident = state.Incident;

        if (e.ProcessId is int pid && incident.SubjectProcessId is int subject)
        {
            if (pid == subject) return true;
            if (_tree.IsDescendant(pid, subject)) return true;
        }

        if (e.Path is not null)
        {
            var path = Normalize(e.Path);
            if (incident.SubjectPath is not null && Normalize(incident.SubjectPath) == path) return true;

            // Cas d'une clé de registre Run qui pointe vers le programme suspect.
            if (state.ExecutablePaths.Contains(path)) return true;
        }

        if (e.Sha256 is not null && state.Hashes.Contains(e.Sha256)) return true;

        return false;
    }

    private static void Update(IncidentState state, Finding finding, SecurityEvent e, DateTimeOffset now)
    {
        var incident = state.Incident;

        IReadOnlyList<Guid> eventIds = incident.EventIds.Contains(e.Id)
            ? incident.EventIds
            : incident.EventIds.Append(e.Id).ToList();
        IReadOnlyList<Guid> findingIds = incident.FindingIds.Contains(finding.Id)
            ? incident.FindingIds
            : incident.FindingIds.Append(finding.Id).ToList();

        state.Incident = incident with
        {
            EventIds = eventIds,
            FindingIds = findingIds,
            SubjectPath = incident.SubjectPath ?? e.Path,
            SubjectProcessId = incident.SubjectProcessId ?? e.ProcessId
        };
        state.UpdatedAt = now;
        Remember(state, e);
    }

    // Retient ce qui permettra de rattacher les prochains événements.
    private static void Remember(IncidentState state, SecurityEvent e)
    {
        if (e.Sha256 is not null) state.Hashes.Add(e.Sha256);

        if (e.Kind == "ProcessStarted" && e.Path is not null)
            state.ExecutablePaths.Add(Normalize(e.Path));

        if (e.Data.TryGetValue("ImagePath", out var image) && !string.IsNullOrWhiteSpace(image))
            state.ExecutablePaths.Add(Normalize(image));
    }

    // Chemins comparés après GetFullPath et mise en minuscules.
    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path).ToLowerInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path.Trim().ToLowerInvariant();
        }
    }

    private sealed class IncidentState
    {
        public IncidentState(Incident incident, DateTimeOffset now)
        {
            Incident = incident;
            UpdatedAt = now;
        }

        public Incident Incident { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public HashSet<string> Hashes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExecutablePaths { get; } = new();
    }
}
