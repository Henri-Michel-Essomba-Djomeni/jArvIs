using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

public class ExplainerTests
{
    private static Explainer NewExplainer(params ILlmProvider[] providers)
    {
        var catalog = ExplanationTestData.RepoCatalog();
        var client = new LlmClient(providers, NullLogger<LlmClient>.Instance);
        return new Explainer(client, new PromptBuilder(new Redactor()), new TemplateExplainer(catalog));
    }

    private static LlmClientTests.FakeProvider Provider(string? answer, string source = LlmSources.Local,
        bool throws = false) => new(source, 0, true, answer, throws);

    [Fact]
    public async Task ExplainDetailedAsync_NoProvider_UsesTemplate_WithOfflineSource()
    {
        var explainer = NewExplainer();
        var report = ExplanationTestData.NewReport(80);

        var result = await explainer.ExplainDetailedAsync(report, CancellationToken.None);

        Assert.Equal(LlmSources.Offline, result.Source);
        Assert.StartsWith("Menace probable", result.Text);
    }

    [Fact]
    public async Task ExplainDetailedAsync_ProviderAnswers_ReturnsItsTextAndSource()
    {
        var explainer = NewExplainer(Provider("jArvIs a réagi à cause d'un comportement inhabituel."));

        var result = await explainer.ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Equal(LlmSources.Local, result.Source);
        Assert.Contains("comportement inhabituel", result.Text);
    }

    [Fact]
    public async Task ExplainDetailedAsync_LongModelAnswer_IsCutAtSixSentences()
    {
        var longAnswer = string.Join(" ", Enumerable.Range(1, 9).Select(i => $"Phrase numéro {i}."));
        var explainer = NewExplainer(Provider(longAnswer));

        var result = await explainer.ExplainDetailedAsync(ExplanationTestData.NewReport(80), CancellationToken.None);

        Assert.Contains("Phrase numéro 6.", result.Text);
        Assert.DoesNotContain("Phrase numéro 7.", result.Text);
    }

    [Fact]
    public async Task ExplainDetailedAsync_ProviderFails_FallsBackToTemplate_AndIsNotCached()
    {
        var provider = Provider(null);
        var explainer = NewExplainer(provider);
        var report = ExplanationTestData.NewReport(80);

        var first = await explainer.ExplainDetailedAsync(report, CancellationToken.None);
        await explainer.ExplainDetailedAsync(report, CancellationToken.None);

        Assert.Equal(LlmSources.Offline, first.Source);
        Assert.Equal(2, provider.Calls);
    }

    [Fact]
    public async Task ExplainDetailedAsync_SameReport_IsCached()
    {
        var provider = Provider("Une explication.");
        var explainer = NewExplainer(provider);
        var report = ExplanationTestData.NewReport(80);

        await explainer.ExplainDetailedAsync(report, CancellationToken.None);
        await explainer.ExplainDetailedAsync(report, CancellationToken.None);

        Assert.Equal(1, provider.Calls);
    }

    [Fact]
    public async Task AnswerAsync_WhyQuestionOffline_GivesTheTemplateExplanation()
    {
        var explainer = NewExplainer();
        var report = ExplanationTestData.NewReport(80);

        var answer = await explainer.AnswerAsync("Pourquoi avez-vous bloqué cette application ?", report,
            CancellationToken.None);

        Assert.StartsWith("Menace probable", answer);
    }

    [Fact]
    public async Task AnswerAsync_WhyWithoutIncident_SaysThereIsNothingToExplain()
    {
        var answer = await NewExplainer().AnswerAsync("POURQUOI ?", null, CancellationToken.None);

        Assert.Equal(Explainer.NoIncidentAnswer, answer);
    }

    [Theory]
    [InlineData("Comment restaurer le fichier ?", Explainer.RestoreAnswer)]
    [InlineData("Je veux annuler l'action", Explainer.RestoreAnswer)]
    [InlineData("C'est un faux positif", Explainer.FalsePositiveAnswer)]
    [InlineData("Vous avez bloqué à tort mon programme", Explainer.FalsePositiveAnswer)]
    [InlineData("Que veut dire le score ?", Explainer.ScoreAnswer)]
    [InlineData("Quelle heure est-il ?", Explainer.HelpAnswer)]
    public async Task AnswerAsync_RoutesKeywordsToFixedAnswers(string question, string expected)
    {
        var answer = await NewExplainer().AnswerAsync(question, null, CancellationToken.None);

        Assert.Equal(expected, answer);
    }

    [Fact]
    public async Task AnswerAsync_ProcedureQuestion_NeverCallsTheModel()
    {
        var provider = Provider("réponse du modèle");
        var explainer = NewExplainer(provider);

        var answer = await explainer.AnswerAsync("Comment restaurer ?", ExplanationTestData.NewReport(80),
            CancellationToken.None);

        Assert.Equal(Explainer.RestoreAnswer, answer);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task AnswerAsync_OtherQuestionWithIncident_CanUseTheModel()
    {
        var explainer = NewExplainer(Provider("Voici ma réponse."));

        var answer = await explainer.AnswerAsync("Que dois-je faire maintenant ?", ExplanationTestData.NewReport(80),
            CancellationToken.None);

        Assert.Equal("Voici ma réponse.", answer);
    }

    [Fact]
    public async Task AnswerAsync_ScoreAnswerExplainsTheThreeBands()
    {
        var answer = await NewExplainer().AnswerAsync("score", null, CancellationToken.None);

        Assert.Contains("0 à 39", answer);
        Assert.Contains("40 à 69", answer);
        Assert.Contains("70 à 100", answer);
    }
}
