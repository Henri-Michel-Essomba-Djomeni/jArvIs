namespace JArvIs.Core.Storage;

public sealed class AdviceLogRepository : IAdviceLogRepository
{
    private readonly Database _db;
    private readonly TimeProvider _time;

    public AdviceLogRepository(Database db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task<Guid> AddAsync(string adviceId, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO advice_log (id, advice_id, shown_at, status, responded_at) VALUES ($id, $advice, $now, 'shown', NULL)";
            cmd.Parameters.AddWithValue("$id", id.ToString());
            cmd.Parameters.AddWithValue("$advice", adviceId);
            cmd.Parameters.AddWithValue("$now", SqliteFormat.Iso(_time.GetUtcNow()));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);
        return id;
    }

    public async Task<bool> SetStatusAsync(Guid logId, string status, CancellationToken ct)
    {
        AdviceStatus.EnsureValid(status);

        var updated = false;
        await _db.WriteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE advice_log
                SET status = $status, responded_at = CASE WHEN $status = 'shown' THEN NULL ELSE $now END
                WHERE id = $id
                """;
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$now", SqliteFormat.Iso(_time.GetUtcNow()));
            cmd.Parameters.AddWithValue("$id", logId.ToString());
            updated = await cmd.ExecuteNonQueryAsync(ct) > 0;
        }, ct);
        return updated;
    }

    public Task<IReadOnlyList<string>> ListIgnoredSinceAsync(DateTimeOffset since, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<string>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT DISTINCT advice_id FROM advice_log
                WHERE status = 'ignored' AND COALESCE(responded_at, shown_at) >= $since
                ORDER BY advice_id
                """;
            cmd.Parameters.AddWithValue("$since", SqliteFormat.Iso(since));
            var ids = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) ids.Add(reader.GetString(0));
            return ids;
        }, ct);

    public Task<IReadOnlyList<AdviceLogEntry>> ListAsync(DateTimeOffset? since, CancellationToken ct) =>
        _db.ReadAsync<IReadOnlyList<AdviceLogEntry>>(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, advice_id, shown_at, status, responded_at FROM advice_log
                WHERE ($since IS NULL OR shown_at >= $since)
                ORDER BY shown_at, id
                """;
            cmd.Parameters.AddWithValue("$since", SqliteFormat.OrNull(since));
            var entries = new List<AdviceLogEntry>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                entries.Add(new AdviceLogEntry(reader.GetGuidText(0), reader.GetString(1), reader.GetDate(2),
                    reader.GetString(3), reader.GetNullableDate(4)));
            return entries;
        }, ct);
}