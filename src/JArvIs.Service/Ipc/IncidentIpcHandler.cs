using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Service.Ipc;

/// <summary>GetIncidents, GetIncidentReport, GetJournal : lecture seule, ouverte à tous les utilisateurs.</summary>
public sealed class IncidentIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "GetIncidents", "GetIncidentReport", "GetJournal" };

    private readonly IIncidentRepository _incidents;
    private readonly IJournal _journal;

    public IncidentIpcHandler(IIncidentRepository incidents, IJournal journal)
    {
        _incidents = incidents;
        _journal = journal;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        switch (messageType)
        {
            case "GetIncidents":
                var incidentsRequest = IpcPayload.Read(payload, new GetIncidentsRequest(null, null));
                var records = await _incidents.ListAsync(incidentsRequest.Status, incidentsRequest.Limit ?? 50, ct);
                return records.Select(r => new IncidentSummary(r.Incident.Id, r.Incident.OpenedAt, r.UpdatedAt,
                    r.Status, r.RiskScore, r.Incident.SubjectPath, r.Incident.SubjectProcessId)).ToList();

            case "GetIncidentReport":
                var incidentId = IpcPayload.Require<IncidentIdRequest>(payload).IncidentId;
                return await _incidents.GetReportAsync(incidentId, ct) ?? throw new IpcException("not_found");

            case "GetJournal":
                var journalRequest = IpcPayload.Read(payload, new GetJournalRequest(null, null, null, null));
                return await _journal.QueryAsync(new JournalQuery(journalRequest.Since, journalRequest.Category,
                    journalRequest.IncidentId, journalRequest.Limit ?? 200), ct);

            default:
                throw new NotSupportedException($"Message non géré : {messageType}");
        }
    }
}