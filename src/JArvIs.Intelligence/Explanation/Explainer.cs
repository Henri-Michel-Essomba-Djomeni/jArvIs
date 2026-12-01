using System.Text.RegularExpressions;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Implémente IExplainer (24.1) : essaie les fournisseurs (local, puis en ligne) et se replie sur le
/// TemplateExplainer. Le texte produit ne sert qu'à être lu, jamais à déclencher une action.
/// </summary>
public sealed class Explainer : IExplainer
{
    public const int MaxSentences = 6;
    public const string RestoreAnswer =
        "Ouvrez l'écran Quarantaine, choisissez le fichier et cliquez sur Restaurer. L'action est journalisée.";
    public const string FalsePositiveAnswer =
        "Dans l'écran Incident, refusez l'action : jArvIs enregistre votre verdict et ne prend aucune mesure.";
    public const string ScoreAnswer =
        "Le score va de 0 à 100. De 0 à 39, jArvIs observe et note l'événement. " +
        "De 40 à 69, il vous demande confirmation avant d'agir. " +
        "De 70 à 100, il agit seul si l'action est réversible, par exemple une quarantaine.";
    public const string HelpAnswer =
        "Je peux expliquer un incident, la quarantaine ou le score. " +
        "Sélectionnez un incident et demandez : pourquoi avez-vous réagi ?";
    public const string NoIncidentAnswer = "Je n'ai pas d'incident à expliquer.";

    private const int CacheLimit = 200;
    private const int MaxQuestionLength = 500;
    private const string ExplainQuestion = "Explique pourquoi jArvIs a réagi.";

    private static readonly Regex SentenceEnd = new(@"(?<=[.!?…])\s+", RegexOptions.Compiled);

    private readonly LlmClient _llm;
    private readonly PromptBuilder _prompts;
    private readonly TemplateExplainer _template;
    private readonly object _lock = new();
    private readonly Dictionary<string, ExplanationResult> _cache = new(StringComparer.Ordinal);

    public Explainer(LlmClient llm, PromptBuilder prompts, TemplateExplainer template)
    {
        _llm = llm;
        _prompts = prompts;
        _template = template;
    }

    public bool OnlineAvailable => _llm.OnlineAvailable;

    public async Task<string> ExplainAsync(IncidentReport report, CancellationToken ct) =>
        (await ExplainDetailedAsync(report, ct).ConfigureAwait(false)).Text;

    public async Task<string> AnswerAsync(string question, IncidentReport? context, CancellationToken ct) =>
        (await AnswerDetailedAsync(question, context, ct).ConfigureAwait(false)).Text;

    public async Task<ExplanationResult> ExplainDetailedAsync(IncidentReport report, CancellationToken ct)
    {
        var key = CacheKey(report);
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached)) return cached;
        }

        var result = await TryLlmAsync(report, ExplainQuestion, ct).ConfigureAwait(false)
                     ?? new ExplanationResult(_template.Explain(report), LlmSources.Offline);

        // Un repli dû à une panne passagère d'un fournisseur disponible n'est pas gardé en cache.
        var cacheable = result.Source != LlmSources.Offline || !_llm.AnyAvailable;
        if (cacheable)
        {
            lock (_lock)
            {
                if (_cache.Count >= CacheLimit) _cache.Clear();
                _cache[key] = result;
            }
        }

        return result;
    }

    public async Task<ExplanationResult> AnswerDetailedAsync(string question, IncidentReport? context, CancellationToken ct)
    {
        var normalized = Normalize(question);

        if (normalized.Contains("pourquoi", StringComparison.Ordinal))
        {
            return context is null
                ? Fixed(NoIncidentAnswer)
                : await ExplainDetailedAsync(context, ct).ConfigureAwait(false);
        }

        // Réponses de procédure : toujours le texte exact du dossier, jamais un modèle.
        if (normalized.Contains("restaur", StringComparison.Ordinal)
            || normalized.Contains("annul", StringComparison.Ordinal))
            return Fixed(RestoreAnswer);

        if (normalized.Contains("faux positif", StringComparison.Ordinal)
            || normalized.Contains("à tort", StringComparison.Ordinal))
            return Fixed(FalsePositiveAnswer);

        if (normalized.Contains("score", StringComparison.Ordinal))
            return Fixed(ScoreAnswer);

        // Autre question : un modèle peut répondre, mais seulement avec un incident sélectionné.
        if (context is not null)
        {
            var answer = await TryLlmAsync(context, question, ct).ConfigureAwait(false);
            if (answer is not null) return answer;
        }

        return Fixed(HelpAnswer);
    }

    private async Task<ExplanationResult?> TryLlmAsync(IncidentReport report, string question, CancellationToken ct)
    {
        if (!_llm.AnyAvailable) return null;

        var prompt = _prompts.Build(report, question);
        var result = await _llm.CompleteAsync(PromptBuilder.SystemPrompt, prompt, ct).ConfigureAwait(false);
        return result is null ? null : new ExplanationResult(LimitSentences(result.Text), result.Source);
    }

    private static ExplanationResult Fixed(string text) => new(text, LlmSources.Offline);

    private static string Normalize(string? question)
    {
        var text = (question ?? string.Empty).Trim();
        if (text.Length > MaxQuestionLength) text = text[..MaxQuestionLength];
        return text.ToLowerInvariant();
    }

    // Garantit « 6 phrases au maximum, sans mise en forme » même si le modèle ne respecte pas la consigne.
    private static string LimitSentences(string text)
    {
        var flat = Regex.Replace(text.Trim(), @"\s+", " ");
        var sentences = SentenceEnd.Split(flat);
        return string.Join(" ", sentences.Take(MaxSentences));
    }

    // La clé change dès que l'incident évolue (nouveau finding, nouvel événement, score, action).
    private static string CacheKey(IncidentReport report) =>
        $"{report.Incident.Id}|{report.Findings.Count}|{report.Events.Count}|{report.Decision.RiskScore}|" +
        $"{report.Actions.Count}|{report.Actions.Count(a => a.Success)}";
}
