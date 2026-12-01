using JArvIs.Core.Models;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Explication hors-ligne, déterministe (24.3) : un titre selon le score, jusqu'à 4 phrases (une par finding,
/// les plus graves d'abord), puis les actions et l'étape suivante. Au plus 6 phrases au total (scénario S8).
/// </summary>
public sealed class TemplateExplainer
{
    private const int MaxFindingSentences = 4;

    private readonly ExplanationCatalog _catalog;

    public TemplateExplainer(ExplanationCatalog catalog) => _catalog = catalog;

    public string Explain(IncidentReport report)
    {
        var sentences = report.Findings
            .OrderByDescending(f => f.Severity)
            .ThenByDescending(f => f.Confidence)
            .ThenBy(f => f.RuleId, StringComparer.Ordinal)
            .Select(SentenceFor)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxFindingSentences)
            .ToList();

        if (sentences.Count == 0) sentences.Add("Aucun détail n'est disponible pour cet incident.");

        sentences.Add(ActionSentence(report));
        sentences.Add(NextStep(report));

        return RiskLevel.Title(report.Decision.RiskScore) + "\n" + string.Join(" ", sentences);
    }

    private string SentenceFor(Finding finding)
    {
        var sentence = _catalog.Find(finding.RuleId);
        if (!string.IsNullOrWhiteSpace(sentence)) return sentence.Trim();

        var summary = finding.Summary.Trim();
        if (summary.Length == 0) return "Une règle de détection s'est déclenchée.";
        return summary.EndsWith('.') ? summary : summary + ".";
    }

    private static bool SomethingWasDone(IncidentReport report) => report.Actions.Any(a => a.Success);

    private static bool Quarantined(IncidentReport report) =>
        SomethingWasDone(report) && report.Decision.Actions.Contains(ActionKind.QuarantineFile);

    private static string ActionSentence(IncidentReport report)
    {
        if (Quarantined(report))
            return "jArvIs a mis le fichier en quarantaine, vous pouvez le restaurer.";
        if (SomethingWasDone(report))
            return "jArvIs a pris une mesure réversible pour vous protéger, vous pouvez l'annuler.";
        return "Aucune action n'a été faite sans votre accord.";
    }

    private static string NextStep(IncidentReport report)
    {
        if (report.Decision.RequiresUserConfirmation)
            return "Étape suivante : confirmez ou refusez l'action proposée.";
        if (Quarantined(report))
            return "Étape suivante : si vous reconnaissez ce fichier, restaurez-le depuis l'écran Quarantaine.";
        if (SomethingWasDone(report))
            return "Étape suivante : annulez la mesure depuis l'écran Incident si vous reconnaissez ce programme.";
        return "Étape suivante : consultez l'incident et refusez l'action si c'est un faux positif.";
    }
}
