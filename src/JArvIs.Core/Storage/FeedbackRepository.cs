namespace JArvIs.Core.Storage;

public sealed class FeedbackRepository : IFeedbackRepository
{
    private readonly Database _db;

    public FeedbackRepository(Database db) => _db = db;

    public async Task AddAsync(FeedbackEntry entry, CancellationToken ct)
    {
        FeedbackVerdict.EnsureValid(entry.Verdict);

        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO feedback (id, incident_id, ts, verdict, note) VALUES ($id, $incident, $ts, $verdict, $note)";
            cmd.Parameters.AddWithValue("$id", entry.Id.ToString());
            cmd.Parameters.AddWithValue("$incident", entry.IncidentId.ToString());
            cmd.Parameters.AddWithValue("$ts", SqliteFormat.Iso(entry.Timestamp));
            cmd.Parameters.AddWithValue("$verdict", entry.Verdict);
            cmd.Parameters.AddWithValue("$note", SqliteFormat.OrNull(entry.Note));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
    }

    public Task<IReadOnlyList<FeedbackEntry>> ListAsync(DateTimeOffset? since, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<FeedbackEntry>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, incident_id, ts, verdict, note FROM feedback
                WHERE ($since IS NULL OR ts >= $since)
                ORDER BY ts, id
                """;
            cmd.Parameters.AddWithValue("$since", SqliteFormat.OrNull(since));
            var list = new List<FeedbackEntry>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                list.Add(new FeedbackEntry(reader.GetGuidText(0), reader.GetGuidText(1), reader.GetDate(2),
                    reader.GetString(3), reader.GetNullableString(4)));
            return list;
        }, ct);
}