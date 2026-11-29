using JArvIs.Core.Models;
using Microsoft.Data.Sqlite;
using DecisionModel = JArvIs.Core.Models.Decision;

namespace JArvIs.Core.Storage;

public sealed class IncidentRepository : IIncidentRepository
{
    private readonly Database _db;
    private readonly TimeProvider _time;

    public IncidentRepository(Database db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task UpsertAsync(Incident incident, int riskScore, string status, string? decisionJson, CancellationToken ct)
    {
        IncidentStatus.EnsureValid(status);

        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO incidents (id, opened_at, updated_at, closed_at, subject_path, subject_pid, risk_score, status, decision_json)
                VALUES ($id, $opened, $now, CASE WHEN $closed = 1 THEN $now ELSE NULL END, $path, $pid, $score, $status, $decision)
                ON CONFLICT(id) DO UPDATE SET
                    updated_at = $now,
                    closed_at = CASE WHEN $closed = 1 THEN COALESCE(incidents.closed_at, $now) ELSE NULL END,
                    subject_path = $path, subject_pid = $pid, risk_score = $score,
                    status = $status, decision_json = $decision
                """;
            cmd.Parameters.AddWithValue("$id", incident.Id.ToString());
            cmd.Parameters.AddWithValue("$opened", SqliteFormat.Iso(incident.OpenedAt));
            cmd.Parameters.AddWithValue("$now", SqliteFormat.Iso(_time.GetUtcNow()));
            cmd.Parameters.AddWithValue("$closed", IncidentStatus.IsClosed(status) ? 1 : 0);
            cmd.Parameters.AddWithValue("$path", SqliteFormat.OrNull(incident.SubjectPath));
            cmd.Parameters.AddWithValue("$pid", SqliteFormat.OrNull(incident.SubjectProcessId));
            cmd.Parameters.AddWithValue("$score", riskScore);
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$decision", SqliteFormat.OrNull(decisionJson));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
    }

    public Task AddFindingAsync(Finding finding, Guid? incidentId, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO findings (id, incident_id, event_id, rule_id, severity, confidence, summary, ts)
                VALUES ($id, $incident, $event, $rule, $severity, $confidence, $summary, $ts)
                ON CONFLICT(id) DO UPDATE SET incident_id = $incident
                """;
            cmd.Parameters.AddWithValue("$id", finding.Id.ToString());
            cmd.Parameters.AddWithValue("$incident", SqliteFormat.OrNull(incidentId?.ToString()));
            cmd.Parameters.AddWithValue("$event", finding.EventId.ToString());
            cmd.Parameters.AddWithValue("$rule", finding.RuleId);
            cmd.Parameters.AddWithValue("$severity", finding.Severity.ToString());
            cmd.Parameters.AddWithValue("$confidence", finding.Confidence);
            cmd.Parameters.AddWithValue("$summary", finding.Summary);
            cmd.Parameters.AddWithValue("$ts", SqliteFormat.Iso(_time.GetUtcNow()));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task AddEventAsync(SecurityEvent securityEvent, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO events (id, ts, source, kind, process_id, path, sha256, data_json)
                VALUES ($id, $ts, $source, $kind, $pid, $path, $sha, $data)
                ON CONFLICT(id) DO NOTHING
                """;
            cmd.Parameters.AddWithValue("$id", securityEvent.Id.ToString());
            cmd.Parameters.AddWithValue("$ts", SqliteFormat.Iso(securityEvent.Timestamp));
            cmd.Parameters.AddWithValue("$source", securityEvent.Source);
            cmd.Parameters.AddWithValue("$kind", securityEvent.Kind);
            cmd.Parameters.AddWithValue("$pid", SqliteFormat.OrNull(securityEvent.ProcessId));
            cmd.Parameters.AddWithValue("$path", SqliteFormat.OrNull(securityEvent.Path));
            cmd.Parameters.AddWithValue("$sha", SqliteFormat.OrNull(securityEvent.Sha256));
            cmd.Parameters.AddWithValue("$data", StorageJson.Serialize(securityEvent.Data));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<IncidentRecord?> GetAsync(Guid id, CancellationToken ct) =>
        _db.ReadAsync(conn => LoadAsync(conn, id, ct), ct);

    public Task<IReadOnlyList<IncidentRecord>> ListAsync(string? status, int limit, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<IncidentRecord>>(async conn =>
        {
            var ids = new List<Guid>();
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT id FROM incidents
                    WHERE ($status IS NULL OR status = $status)
                    ORDER BY updated_at DESC, id LIMIT $limit
                    """;
                cmd.Parameters.AddWithValue("$status", SqliteFormat.OrNull(status));
                cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) ids.Add(reader.GetGuidText(0));
            }

            var records = new List<IncidentRecord>();
            foreach (var id in ids)
            {
                var record = await LoadAsync(conn, id, ct);
                if (record is not null) records.Add(record);
            }
            return records;
        }, ct);

    public Task<IncidentReport?> GetReportAsync(Guid id, CancellationToken ct) =>
        _db.ReadAsync<IncidentReport?>(async conn =>
        {
            var record = await LoadAsync(conn, id, ct);
            if (record is null) return null;

            var findings = new List<Finding>();
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, event_id, rule_id, severity, confidence, summary FROM findings WHERE incident_id = $id ORDER BY ts, id";
                cmd.Parameters.AddWithValue("$id", id.ToString());
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    findings.Add(new Finding(reader.GetGuidText(0), reader.GetGuidText(1), reader.GetString(2),
                        Enum.Parse<Severity>(reader.GetString(3)), reader.GetDouble(4), reader.GetString(5)));
            }

            var events = new List<SecurityEvent>();
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT id, ts, source, kind, process_id, path, sha256, data_json FROM events
                    WHERE id IN (SELECT event_id FROM findings WHERE incident_id = $id)
                    ORDER BY ts, id
                    """;
                cmd.Parameters.AddWithValue("$id", id.ToString());
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    events.Add(new SecurityEvent(reader.GetGuidText(0), reader.GetDate(1), reader.GetString(2),
                        reader.GetString(3), reader.GetNullableInt(4), reader.GetNullableString(5),
                        reader.GetNullableString(6),
                        StorageJson.Deserialize<Dictionary<string, string>>(reader.GetString(7))
                        ?? new Dictionary<string, string>()));
            }

            var actions = new List<ActionResult>();
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, success, message, undo_data_json FROM actions WHERE incident_id = $id ORDER BY executed_at, id";
                cmd.Parameters.AddWithValue("$id", id.ToString());
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    actions.Add(new ActionResult(reader.GetGuidText(0), reader.GetInt32(1) == 1,
                        reader.GetString(2), !reader.IsDBNull(3)));
            }

            return new IncidentReport(record.Incident, events, findings, ReadDecision(record), actions);
        }, ct);

    private static DecisionModel ReadDecision(IncidentRecord record)
    {
        var none = new DecisionModel(record.Incident.Id, record.RiskScore, new[] { ActionKind.Observe }, false,
            "Aucune décision enregistrée.");
        if (record.DecisionJson is null) return none;

        try
        {
            return StorageJson.Deserialize<DecisionModel>(record.DecisionJson) ?? none;
        }
        catch (System.Text.Json.JsonException)
        {
            return none;
        }
    }

    private static async Task<IncidentRecord?> LoadAsync(SqliteConnection conn, Guid id, CancellationToken ct)
    {
        DateTimeOffset opened, updated;
        DateTimeOffset? closed;
        string? path, decision;
        int? pid;
        int score;
        string status;

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT opened_at, updated_at, closed_at, subject_path, subject_pid, risk_score, status, decision_json FROM incidents WHERE id = $id";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return null;

            opened = reader.GetDate(0);
            updated = reader.GetDate(1);
            closed = reader.GetNullableDate(2);
            path = reader.GetNullableString(3);
            pid = reader.GetNullableInt(4);
            score = reader.GetInt32(5);
            status = reader.GetString(6);
            decision = reader.GetNullableString(7);
        }

        var findingIds = new List<Guid>();
        var eventIds = new List<Guid>();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, event_id FROM findings WHERE incident_id = $id ORDER BY ts, id";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                findingIds.Add(reader.GetGuidText(0));
                var eventId = reader.GetGuidText(1);
                if (!eventIds.Contains(eventId)) eventIds.Add(eventId);
            }
        }

        return new IncidentRecord(new Incident(id, opened, eventIds, findingIds, path, pid), score, status, decision, updated, closed);
    }
}