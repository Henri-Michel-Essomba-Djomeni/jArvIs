using System.IO;
using System.Text.Json;

namespace JArvIs.UI.ViewModels;

public sealed record IncidentRowDto(
    Guid Id, DateTimeOffset OpenedAt, DateTimeOffset UpdatedAt,
    string Status, int RiskScore, string? SubjectPath, int? SubjectPid)
{
    public string Label => SubjectPath is null
        ? $"Processus {SubjectPid}"
        : Path.GetFileName(SubjectPath);
}

// Severity en JsonElement : marche que le service l'envoie en texte ou en nombre.
public sealed record FindingDto(string RuleId, JsonElement Severity, double Confidence, string Summary)
{
    public string SeverityText => Severity.ToString();
}

public sealed record IncidentInfoDto(Guid Id, DateTimeOffset OpenedAt, string? SubjectPath, int? SubjectProcessId);
public sealed record DecisionDto(int RiskScore, bool RequiresUserConfirmation, string Reasoning);
public sealed record ActionResultDto(bool Success, string Message, bool Reversible);

public sealed record IncidentReportDto(
    IncidentInfoDto Incident, List<FindingDto> Findings,
    DecisionDto Decision, List<ActionResultDto> Actions);