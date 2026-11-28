using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;

public sealed class SqliteJournal : IJournal
{
    private readonly Database _db;

    public SqliteJournal(Database db) => _db = db;

    public Task AppendAsync(JournalEntry entry, CancellationToken ct) =>
        _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO journal (id, ts, level, category, message, incident_id, data_json) " +
                "VALUES ($id, $ts, $level, $category, $message, $incident, $data)";
            cmd.Parameters.AddWithValue("$id", entry.Id.ToString());
            cmd.Parameters.AddWithValue("$ts", SqliteFormat.Iso(entry.Timestamp));
            cmd.Parameters.AddWithValue("$level", entry.Level);
            cmd.Parameters.AddWithValue("$category", entry.Category);
            cmd.Parameters.AddWithValue("$message", entry.Message);
            cmd.Parameters.AddWithValue("$incident", SqliteFormat.OrNull(entry.IncidentId?.ToString()));
            cmd.Parameters.AddWithValue("$data", SqliteFormat.OrNull(entry.DataJson));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

    public Task<IReadOnlyList<JournalEntry>> QueryAsync(JournalQuery query, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<JournalEntry>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            var conditions = new List<string>();

            if (query.Since is { } since)
            {
                conditions.Add("ts >= $since");
                cmd.Parameters.AddWithValue("$since", SqliteFormat.Iso(since));
            }
            if (query.Category is { } category)
            {
                conditions.Add("category = $category");
                cmd.Parameters.AddWithValue("$category", category);
            }
            if (query.IncidentId is { } incidentId)
            {
                conditions.Add("incident_id = $incident");
                cmd.Parameters.AddWithValue("$incident", incidentId.ToString());
            }

            cmd.CommandText =
                "SELECT id, ts, level, category, message, incident_id, data_json FROM journal" +
                (conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : "") +
                " ORDER BY ts DESC LIMIT $limit";
            cmd.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 10_000));

            var entries = new List<JournalEntry>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                entries.Add(new JournalEntry(
                    Guid.Parse(reader.GetString(0)),
                    SqliteFormat.ParseIso(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : Guid.Parse(reader.GetString(5)),
                    reader.IsDBNull(6) ? null : reader.GetString(6)));
            }
            return entries;
        }, ct);
}