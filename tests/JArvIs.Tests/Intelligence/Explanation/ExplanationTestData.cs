using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Intelligence.Explanation;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Explanation;

/// <summary>Outils partagés par les tests de l'assistant D11.</summary>
internal static class ExplanationTestData
{
    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null
               && !File.Exists(Path.Combine(dir.FullName, "JArvIs.sln"))
               && !File.Exists(Path.Combine(dir.FullName, "JArvIs.slnx")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    public static ExplanationCatalog RepoCatalog() =>
        new(new JArvIsPaths(FindRepoRoot()), NullLogger<ExplanationCatalog>.Instance);

    public static Finding NewFinding(string ruleId, Severity severity = Severity.High, double confidence = 0.9,
        string summary = "résumé du finding") =>
        new(Guid.NewGuid(), Guid.NewGuid(), ruleId, severity, confidence, summary);

    public static IncidentReport NewReport(int score, IEnumerable<Finding>? findings = null,
        bool requiresConfirmation = false, ActionKind[]? plannedActions = null, bool actionSucceeded = false,
        string? subjectPath = null, string reasoning = "règles du chapitre 10")
    {
        var incident = new Incident(Guid.NewGuid(), DateTimeOffset.UtcNow, Array.Empty<Guid>(), Array.Empty<Guid>(),
            subjectPath, null);
        var decision = new JArvIs.Core.Models.Decision(incident.Id, score, plannedActions ?? Array.Empty<ActionKind>(),
            requiresConfirmation, reasoning);
        var results = actionSucceeded
            ? new[] { new ActionResult(Guid.NewGuid(), true, "ok", true) }
            : Array.Empty<ActionResult>();

        return new IncidentReport(incident, Array.Empty<SecurityEvent>(),
            (findings ?? new[] { NewFinding("D06-MASS-MODIFY") }).ToList(), decision, results);
    }
}
