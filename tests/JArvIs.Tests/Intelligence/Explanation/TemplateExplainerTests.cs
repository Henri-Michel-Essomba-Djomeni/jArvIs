using System.Text.RegularExpressions;
using JArvIs.Core.Models;
using JArvIs.Intelligence.Explanation;

namespace JArvIs.Tests.Intelligence.Explanation;

public class TemplateExplainerTests
{
    private static TemplateExplainer NewExplainer() => new(ExplanationTestData.RepoCatalog());

    [Fact]
    public void Explain_SameReport_GivesSameText()
    {
        var report = ExplanationTestData.NewReport(80);
        var explainer = NewExplainer();

        Assert.Equal(explainer.Explain(report), explainer.Explain(report));
    }

    [Theory]
    [InlineData(0, "Activité inhabituelle")]
    [InlineData(39, "Activité inhabituelle")]
    [InlineData(40, "Activité suspecte")]
    [InlineData(69, "Activité suspecte")]
    [InlineData(70, "Menace probable")]
    [InlineData(100, "Menace probable")]
    public void Explain_TitleFollowsScoreLimits(int score, string expectedTitle)
    {
        var text = NewExplainer().Explain(ExplanationTestData.NewReport(score));

        Assert.StartsWith(expectedTitle, text);
    }

    [Fact]
    public void Explain_KnownRule_UsesCatalogSentence()
    {
        var text = NewExplainer().Explain(ExplanationTestData.NewReport(80,
            new[] { ExplanationTestData.NewFinding("D06-MASS-MODIFY") }));

        Assert.Contains("ransomware", text);
    }

    [Fact]
    public void Explain_UnknownRule_FallsBackToFindingSummary()
    {
        var text = NewExplainer().Explain(ExplanationTestData.NewReport(50,
            new[] { ExplanationTestData.NewFinding("D99-NOUVELLE-REGLE", Severity.Low, 0.5, "Un résumé inédit") }));

        Assert.Contains("Un résumé inédit.", text);
    }

    [Fact]
    public void Explain_KeepsFourMostSevereFindings()
    {
        var catalog = ExplanationTestData.RepoCatalog();
        var findings = new[]
        {
            ExplanationTestData.NewFinding("D05-NO-HTTPS", Severity.Low),
            ExplanationTestData.NewFinding("D01-HEUR-UNSIGNED", Severity.Low),
            ExplanationTestData.NewFinding("D02-RUN-KEY-ADDED", Severity.Medium),
            ExplanationTestData.NewFinding("D06-MASS-MODIFY", Severity.High),
            ExplanationTestData.NewFinding("D09-REP-BAD-IP", Severity.High),
            ExplanationTestData.NewFinding("D01-HASH-KNOWN-BAD", Severity.Critical)
        };

        var text = new TemplateExplainer(catalog).Explain(ExplanationTestData.NewReport(90, findings));

        Assert.Contains(catalog.Find("D01-HASH-KNOWN-BAD")!, text);
        Assert.Contains(catalog.Find("D06-MASS-MODIFY")!, text);
        Assert.Contains(catalog.Find("D09-REP-BAD-IP")!, text);
        Assert.Contains(catalog.Find("D02-RUN-KEY-ADDED")!, text);
        Assert.DoesNotContain(catalog.Find("D05-NO-HTTPS")!, text);
    }

    [Fact]
    public void Explain_MostSevereFindingComesFirst()
    {
        var catalog = ExplanationTestData.RepoCatalog();
        var findings = new[]
        {
            ExplanationTestData.NewFinding("D01-HEUR-UNSIGNED", Severity.Low),
            ExplanationTestData.NewFinding("D01-HASH-KNOWN-BAD", Severity.Critical)
        };

        var text = new TemplateExplainer(catalog).Explain(ExplanationTestData.NewReport(90, findings));

        Assert.True(text.IndexOf(catalog.Find("D01-HASH-KNOWN-BAD")!, StringComparison.Ordinal)
                    < text.IndexOf(catalog.Find("D01-HEUR-UNSIGNED")!, StringComparison.Ordinal));
    }

    [Fact]
    public void Explain_SuccessfulQuarantine_MentionsRestore()
    {
        var report = ExplanationTestData.NewReport(90, plannedActions: new[] { ActionKind.QuarantineFile },
            actionSucceeded: true);

        var text = NewExplainer().Explain(report);

        Assert.Contains("quarantaine", text);
        Assert.Contains("restaur", text);
    }

    [Fact]
    public void Explain_NothingDone_SaysNoActionWithoutAgreement()
    {
        var report = ExplanationTestData.NewReport(50, requiresConfirmation: true);

        var text = NewExplainer().Explain(report);

        Assert.Contains("Aucune action n'a été faite sans votre accord.", text);
        Assert.Contains("confirmez ou refusez", text);
    }

    [Fact]
    public void Explain_NeverMoreThanSixSentences()
    {
        var findings = new[]
        {
            ExplanationTestData.NewFinding("D01-HASH-KNOWN-BAD", Severity.Critical),
            ExplanationTestData.NewFinding("D06-MASS-MODIFY"),
            ExplanationTestData.NewFinding("D09-REP-BAD-IP"),
            ExplanationTestData.NewFinding("D02-RUN-KEY-ADDED", Severity.Medium),
            ExplanationTestData.NewFinding("D01-HEUR-UNSIGNED", Severity.Low)
        };

        var text = NewExplainer().Explain(ExplanationTestData.NewReport(95, findings,
            plannedActions: new[] { ActionKind.QuarantineFile }, actionSucceeded: true));

        var sentences = Regex.Split(text.Trim(), @"(?<=[.!?])\s+");
        Assert.True(sentences.Length <= 6, $"{sentences.Length} phrases : {text}");
    }
}
