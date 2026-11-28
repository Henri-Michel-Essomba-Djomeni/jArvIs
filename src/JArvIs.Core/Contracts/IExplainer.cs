using JArvIs.Core.Models;

namespace JArvIs.Core.Contracts;

public interface IExplainer
{
    Task<string> ExplainAsync(IncidentReport report, CancellationToken ct);
    Task<string> AnswerAsync(string question, IncidentReport? context, CancellationToken ct);
}