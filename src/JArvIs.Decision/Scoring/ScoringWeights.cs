using JArvIs.Core.Models;

namespace JArvIs.Decision.Scoring;

/// <summary>Poids du 10.3 et règles de confiance, avec les valeurs du dossier.</summary>
public sealed record ScoringWeights
{
    public IReadOnlyDictionary<Severity, int> BasePoints { get; init; } = new Dictionary<Severity, int>
    {
        [Severity.Info] = 5,
        [Severity.Low] = 15,
        [Severity.Medium] = 35,
        [Severity.High] = 60,
        [Severity.Critical] = 85
    };

    public int ModuleBonus { get; init; } = 10;
    public int ModuleBonusCap { get; init; } = 30;

    /// <summary>Hash en liste blanche : score forcé à 0.</summary>
    public string KnownGoodHashRuleId { get; init; } = "D01-TRUST-KNOWN-GOOD-HASH";

    /// <summary>Preuves de confiance : points soustraits au score.</summary>
    public IReadOnlyDictionary<string, int> TrustPenalties { get; init; } = new Dictionary<string, int>
    {
        ["D01-TRUST-MS-SIGNED"] = 30,
        ["D09-REP-CLEAN"] = 20
    };

    public bool IsTrustRule(string ruleId) => ruleId == KnownGoodHashRuleId || TrustPenalties.ContainsKey(ruleId);
}