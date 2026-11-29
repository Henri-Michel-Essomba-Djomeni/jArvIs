using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;

public interface IIncidentRepository
{
    Task UpsertAsync(Incident incident, int riskScore, string status, string? decisionJson, CancellationToken ct);
    Task AddFindingAsync(Finding finding, Guid? incidentId, CancellationToken ct);
    Task AddEventAsync(SecurityEvent securityEvent, CancellationToken ct);
    Task<IncidentRecord?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<IncidentRecord>> ListAsync(string? status, int limit, CancellationToken ct);
    Task<IncidentReport?> GetReportAsync(Guid id, CancellationToken ct);
}