using JArvIs.Core.Models;

namespace JArvIs.Decision.Scoring;

/// <summary>Algorithme du 10.3 : OU probabiliste, bonus de corrélation, règles de confiance.</summary>
public sealed class RiskScorer
{
    private readonly ScoringWeights _weights;

    public RiskScorer(ScoringWeights weights) => _weights = weights;

    public ScoreBreakdown Compute(IReadOnlyList<Finding> findings)
    {
        if (findings.Any(f => f.RuleId == _weights.KnownGoodHashRuleId))
            return new ScoreBreakdown(0, 0, 0, 0, true, Array.Empty<string>());

        // Les preuves de confiance ne sont pas des risques : elles ne comptent ni en points ni en modules.
        var risk = findings.Where(f => !_weights.IsTrustRule(f.RuleId)).ToList();

        var remaining = 1.0;
        foreach (var finding in risk)
        {
            var points = _weights.BasePoints.GetValueOrDefault(finding.Severity) * Math.Clamp(finding.Confidence, 0.0, 1.0);
            remaining *= 1.0 - points / 100.0;
        }
        var combined = 100.0 * (1.0 - remaining);

        var modules = risk
            .Select(f => ModuleOf(f.RuleId))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();
        var bonus = Math.Min(Math.Max(modules.Count - 1, 0) * _weights.ModuleBonus, _weights.ModuleBonusCap);

        var penalty = findings
            .Select(f => f.RuleId)
            .Distinct(StringComparer.Ordinal)
            .Where(id => _weights.TrustPenalties.ContainsKey(id))
            .Sum(id => _weights.TrustPenalties[id]);

        // Arrondi préalable à 9 décimales : 100 × (1 − (1 − 0,075)) vaut 7,4999999… en flottant et doit donner 8.
        var raw = Math.Round(combined + bonus - penalty, 9);
        var score = Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 0, 100);
        return new ScoreBreakdown(score, combined, bonus, penalty, false, modules);
    }

    // Le module est le préfixe du RuleId : « D01 » dans « D01-YARA-EICAR ».
    private static string ModuleOf(string ruleId)
    {
        var dash = ruleId.IndexOf('-');
        return dash < 0 ? ruleId : ruleId[..dash];
    }
}