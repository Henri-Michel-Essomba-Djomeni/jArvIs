using JArvIs.Core.Models;

namespace JArvIs.Service.Orchestration;

/// <summary>Contenu de <c>Logs\evidence\&lt;incidentId&gt;.json</c> : rapport complet et empreintes SHA-256.</summary>
public sealed record EvidenceDocument(
    Guid IncidentId,
    DateTimeOffset CapturedAt,
    string ReportSha256,
    IReadOnlyDictionary<string, string> FileSha256,
    IncidentReport Report);
