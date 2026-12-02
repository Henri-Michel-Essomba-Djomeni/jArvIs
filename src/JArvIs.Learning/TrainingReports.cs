namespace JArvIs.Learning;

/// <summary>Résultat de la validation « scénario jamais vu » (14.5.4). Auc est null si le test n'a pas pu être fait.</summary>
public sealed record ScenarioResult(string Scenario, int Examples, double? Auc, double? Recall, string? Remark);

/// <summary>Contenu de risk.metrics.json : exactitude, précision, rappel, AUC, matrice de confusion, résultats par scénario.</summary>
public sealed record TrainingReport(
    int Version, DateTimeOffset Date, ModelMetrics Best, IReadOnlyList<ModelMetrics> Algorithms,
    IReadOnlyList<ScenarioResult> Scenarios, int SyntheticExamples, int RealExamples);

/// <summary>Une ligne de metrics.history.jsonl : date, nombre d'exemples, AUC, faux positifs, faux négatifs.</summary>
public sealed record HistoryEntry(
    DateTimeOffset Date, int Version, string Algorithm, int Examples, int RealExamples,
    double Auc, int FalsePositives, int FalseNegatives, bool Accepted);

public sealed record TrainingRunResult(TrainingReport Report, bool Accepted, string Message);
