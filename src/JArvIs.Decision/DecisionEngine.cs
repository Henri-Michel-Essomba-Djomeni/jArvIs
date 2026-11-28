using System.Net;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Decision.Planning;
using JArvIs.Decision.Safety;
using JArvIs.Decision.Scoring;
using DecisionModel = JArvIs.Core.Models.Decision;

namespace JArvIs.Decision;

/// <summary>Assemble score, protections et planification. Aucun modèle opaque : chaque point s'explique.</summary>
public sealed class DecisionEngine : IDecisionEngine
{
    private readonly RiskScorer _scorer;
    private readonly ActionPlanner _planner;
    private readonly ProtectedTargets _protected;
    private readonly IProcessResolver _processes;
    private readonly RecentEvents _recent;

    public DecisionEngine(RiskScorer scorer, ActionPlanner planner, ProtectedTargets protectedTargets,
        IProcessResolver processes, RecentEvents recent)
    {
        _scorer = scorer;
        _planner = planner;
        _protected = protectedTargets;
        _processes = processes;
        _recent = recent;
    }

    public DecisionModel Decide(Incident incident, IReadOnlyList<Finding> findings, AutonomyConfig config)
    {
        var breakdown = _scorer.Compute(findings);
        var targets = ResolveTargets(incident);
        var plan = _planner.Plan(breakdown.Score, targets, config);

        return new DecisionModel(incident.Id, breakdown.Score, plan.Actions, plan.RequiresUserConfirmation,
            BuildReasoning(breakdown, findings, plan));
    }

    private IncidentTargets ResolveTargets(Incident incident)
    {
        var protectedTarget = !string.IsNullOrEmpty(incident.SubjectPath) && _protected.IsProtectedFile(incident.SubjectPath);

        if (incident.SubjectProcessId is { } pid)
        {
            var identity = _processes.Resolve(pid);
            if (_protected.IsProtectedProcess(pid, identity?.Name, identity?.ImagePath))
                protectedTarget = true;
        }

        return new IncidentTargets(incident.SubjectProcessId, incident.SubjectPath, PublicAddresses(incident), protectedTarget);
    }

    // IP publiques distinctes des événements ConnectionOpened du processus de l'incident (11.7).
    private IReadOnlyList<string> PublicAddresses(Incident incident)
    {
        if (incident.SubjectProcessId is not { } pid) return Array.Empty<string>();

        return _recent.GetMany(incident.EventIds)
            .Where(e => e.Kind == "ConnectionOpened" && e.ProcessId == pid)
            .Select(e => e.Data.TryGetValue("RemoteAddress", out var address) ? address : null)
            .Where(address => address is not null && IPAddress.TryParse(address, out var ip) && NetworkAddress.IsPublic(ip))
            .Select(address => address!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static string BuildReasoning(ScoreBreakdown breakdown, IReadOnlyList<Finding> findings, PlanOutcome plan)
    {
        var details = new List<string>();

        if (breakdown.Modules.Count > 1)
            details.Add($"{breakdown.Modules.Count} modules concordants ({string.Join(", ", breakdown.Modules)})");

        bool Has(string ruleId) => findings.Any(f => f.RuleId == ruleId);
        if (Has("D01-HEUR-UNSIGNED")) details.Add("fichier non signé");
        if (Has("D01-HEUR-FROM-INTERNET")) details.Add("téléchargé depuis Internet");
        if (Has("D09-REP-BAD-IP")) details.Add("connexion vers une IP signalée");
        if (Has("D01-TRUST-MS-SIGNED")) details.Add("signé Microsoft");
        if (Has("D09-REP-CLEAN")) details.Add("réputation saine");
        if (breakdown.ForcedZero) details.Add("hash connu sûr");

        details.Add(plan.Mode switch
        {
            PlanMode.Observe => "observation seule",
            PlanMode.AskUser => "confirmation requise",
            PlanMode.AutoAct => "action automatique réversible",
            PlanMode.ProtectedTarget => "cible protégée, aucune action automatique",
            PlanMode.CoolingDown => "action déjà exécutée récemment",
            _ => "observation seule"
        });

        return $"Score {breakdown.Score} : {string.Join(" ; ", details)}.";
    }
}